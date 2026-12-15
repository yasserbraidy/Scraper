using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Features.Ai;
using Scraper.Application.Features.Processing;
using Scraper.Domain.Enums;
using Scraper.Infrastructure.Ai;

namespace Scraper.UnitTests;

public class AiJobTests
{
    private static AiJob Job(int attempt = 0) => new(AiJobType.ChunkPage, Guid.Parse("11111111-1111-1111-1111-111111111111"), Guid.NewGuid(), attempt);

    private static (AiJobFailurePolicy Policy, InMemoryAiDeadLetters Dead, NoopUnitOfWork Uow) Policy(int maxAttempts = 3)
    {
        var dead = new InMemoryAiDeadLetters();
        var uow = new NoopUnitOfWork();
        var options = Microsoft.Extensions.Options.Options.Create(new AiOptions { MaxAttempts = maxAttempts, BackoffBaseSeconds = 2, BackoffMaxSeconds = 60 });
        return (new AiJobFailurePolicy(dead, uow, options, TimeProvider.System, NullLogger<AiJobFailurePolicy>.Instance), dead, uow);
    }

    private sealed class StubHandler(Func<Task> action) : IAiJobHandler
    {
        public AiJobType Type => AiJobType.ChunkPage;
        public Task HandleAsync(AiJob job, CancellationToken ct) => action();
    }

    private static ProcessAiJobHandler Handler(Func<Task>? action, AiJobFailurePolicy policy) =>
        new(action is null ? [] : [new StubHandler(action)], policy, NullLogger<ProcessAiJobHandler>.Instance);

    /// <summary>A transient failure is retried with a backoff delay and the attempt counter in the message, without a dead-letter row.</summary>
    [Fact]
    public async Task A_transient_failure_is_retried_with_backoff()
    {
        var (policy, dead, _) = Policy();

        var disposition = await policy.HandleAsync(Job(), "429", transient: true, retryAfter: null, CancellationToken.None);

        var retry = Assert.IsType<JobDisposition.Retry>(disposition);
        Assert.True(retry.Delay >= TimeSpan.FromSeconds(1));
        Assert.Empty(dead.Rows);
        Assert.Equal(1, Job().NextAttempt().Attempt);
    }

    /// <summary>A provider Retry-After is a floor for the retry delay.</summary>
    [Fact]
    public async Task Retry_after_from_the_provider_is_honoured()
    {
        var (policy, _, _) = Policy();

        var disposition = await policy.HandleAsync(Job(), "429", transient: true, retryAfter: TimeSpan.FromSeconds(45), CancellationToken.None);

        Assert.True(Assert.IsType<JobDisposition.Retry>(disposition).Delay >= TimeSpan.FromSeconds(45));
    }

    /// <summary>When the attempts are used up the job is recorded in the dead-letter table, once, and mirrored to the queue.</summary>
    [Fact]
    public async Task Exhausted_retries_are_dead_lettered_once()
    {
        var (policy, dead, uow) = Policy(maxAttempts: 3);

        var first = await policy.HandleAsync(Job(attempt: 2), "still failing", transient: true, null, CancellationToken.None);
        var second = await policy.HandleAsync(Job(attempt: 2), "still failing again", transient: true, null, CancellationToken.None);

        Assert.IsType<JobDisposition.Dead>(first);
        Assert.IsType<JobDisposition.Dead>(second);
        var row = Assert.Single(dead.Rows);
        Assert.Equal("still failing again", row.LastError);
        Assert.Equal(2, uow.Saves);
    }

    /// <summary>A permanent failure (bad key, rejected request) is dead-lettered at once, without using the other attempts.</summary>
    [Fact]
    public async Task A_permanent_failure_is_dead_lettered_immediately()
    {
        var (policy, dead, _) = Policy(maxAttempts: 5);

        var disposition = await policy.HandleAsync(Job(), "invalid api key", transient: false, null, CancellationToken.None);

        Assert.IsType<JobDisposition.Dead>(disposition);
        Assert.Single(dead.Rows);
    }

    /// <summary>A job type nobody handles is a permanent failure, not an endless retry.</summary>
    [Fact]
    public async Task A_job_without_a_handler_is_dead_lettered()
    {
        var (policy, dead, _) = Policy();

        var result = await Handler(null, policy).Handle(new ProcessAiJobCommand(Job()), CancellationToken.None);

        Assert.IsType<JobDisposition.Dead>(result.Value);
        Assert.Contains("No handler", Assert.Single(dead.Rows).LastError);
    }

    /// <summary>A handler that completes gives a Completed disposition, so the message is acknowledged.</summary>
    [Fact]
    public async Task A_successful_handler_completes_the_job()
    {
        var (policy, _, _) = Policy();

        var result = await Handler(() => Task.CompletedTask, policy).Handle(new ProcessAiJobCommand(Job()), CancellationToken.None);

        Assert.IsType<JobDisposition.Completed>(result.Value);
    }

    /// <summary>The provider's transient flag decides between retry and dead letter; an unexpected exception counts as transient.</summary>
    [Fact]
    public async Task Handler_failures_are_classified_by_type()
    {
        var (policy, _, _) = Policy();

        var transient = await Handler(() => throw new AiProviderException("slow", transient: true), policy).Handle(new ProcessAiJobCommand(Job()), CancellationToken.None);
        var permanent = await Handler(() => throw new AiProviderException("bad key", transient: false), policy).Handle(new ProcessAiJobCommand(Job()), CancellationToken.None);
        var crash = await Handler(() => throw new InvalidOperationException("bug"), policy).Handle(new ProcessAiJobCommand(Job()), CancellationToken.None);

        Assert.IsType<JobDisposition.Retry>(transient.Value);
        Assert.IsType<JobDisposition.Dead>(permanent.Value);
        Assert.IsType<JobDisposition.Retry>(crash.Value);
    }

    /// <summary>The job key identifies the work (type and page version) so a re-published job is recognised, and the job survives JSON.</summary>
    [Fact]
    public void A_job_has_a_stable_key_and_round_trips_through_json()
    {
        var job = Job(attempt: 2);
        var json = JsonSerializer.Serialize(job, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var back = JsonSerializer.Deserialize<AiJob>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.Equal(job, back);
        Assert.Equal("ChunkPage:11111111111111111111111111111111", job.Key);
    }

    // --- OpenAI implementation: error classification, key handling, request/response mapping (no network) ---

    /// <summary>A 429 is transient and keeps the provider's Retry-After; a 5xx is transient too.</summary>
    [Fact]
    public void Rate_limits_and_server_errors_are_transient()
    {
        var limited = OpenAiHttp.Classify(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(TimeSpan.FromSeconds(7)), "{\"error\":{\"message\":\"slow down\"}}");
        var server = OpenAiHttp.Classify(HttpStatusCode.BadGateway, null, "oops");

        Assert.True(limited.Transient);
        Assert.Equal(TimeSpan.FromSeconds(7), limited.RetryAfter);
        Assert.Contains("slow down", limited.Message);
        Assert.True(server.Transient);
    }

    /// <summary>An exhausted quota, an invalid key and a malformed request will not heal by retrying: they are permanent.</summary>
    [Fact]
    public void Quota_auth_and_request_errors_are_permanent()
    {
        Assert.False(OpenAiHttp.Classify(HttpStatusCode.TooManyRequests, null, "{\"error\":{\"code\":\"insufficient_quota\",\"message\":\"quota\"}}").Transient);
        Assert.False(OpenAiHttp.Classify(HttpStatusCode.Unauthorized, null, "{\"error\":{\"message\":\"bad key\"}}").Transient);
        Assert.False(OpenAiHttp.Classify(HttpStatusCode.BadRequest, null, "not json").Transient);
    }

    /// <summary>A missing key fails the job permanently with a clear message that names the variable but never a value.</summary>
    [Fact]
    public void A_missing_key_is_a_clear_permanent_failure()
    {
        var provider = new OpenAiKeyProvider(() => null);

        var ex = Assert.Throws<AiProviderException>(provider.Get);

        Assert.False(ex.Transient);
        Assert.Contains("OPENAI_API_KEY", ex.Message);
        Assert.Equal("sk-test", new OpenAiKeyProvider(() => "  sk-test ").Get());
    }

    private sealed class CapturingHandler(string responseJson, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public string? RequestBody { get; private set; }
        public string? Authorization { get; private set; }
        public Uri? Uri { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Authorization = request.Headers.Authorization?.ToString();
            Uri = request.RequestUri;
            return new HttpResponseMessage(status) { Content = new StringContent(responseJson, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static OpenAiHttp Http(CapturingHandler handler) => new(
        new StubFactory(handler),
        new OpenAiKeyProvider(() => "sk-test"),
        Microsoft.Extensions.Options.Options.Create(new AiOptions { BaseUrl = "https://example.test/v1" }));

    /// <summary>The embeddings client sends the configured model and dimension, returns vectors in input order and reports the tokens.</summary>
    [Fact]
    public async Task The_embedding_client_maps_request_and_response()
    {
        var handler = new CapturingHandler("""{"model":"m","data":[{"index":1,"embedding":[3,4]},{"index":0,"embedding":[1,2]}],"usage":{"prompt_tokens":12}}""");

        var result = await new OpenAiEmbeddingClient(Http(handler)).EmbedAsync(["a", "b"], "m", 2, CancellationToken.None);

        Assert.Equal([1f, 2f], result.Vectors[0]);
        Assert.Equal([3f, 4f], result.Vectors[1]);
        Assert.Equal(12, result.InputTokens);
        Assert.Equal("https://example.test/v1/embeddings", handler.Uri?.ToString());
        Assert.Contains("\"dimensions\":2", handler.RequestBody);
        Assert.Equal("Bearer sk-test", handler.Authorization);
    }

    /// <summary>The chat client asks for JSON output when requested and maps the content and token counts.</summary>
    [Fact]
    public async Task The_chat_client_maps_request_and_response()
    {
        var handler = new CapturingHandler("""{"model":"m","choices":[{"message":{"content":"{\"a\":1}"}}],"usage":{"prompt_tokens":10,"completion_tokens":3}}""");

        var result = await new OpenAiLlmClient(Http(handler)).CompleteAsync(new LlmRequest("sys", "usr", true, 100, "v1"), "m", CancellationToken.None);

        Assert.Equal("{\"a\":1}", result.Text);
        Assert.Equal((10, 3), (result.InputTokens, result.OutputTokens));
        Assert.Contains("json_object", handler.RequestBody);
        Assert.DoesNotContain("sk-test", handler.RequestBody);
    }

    /// <summary>An HTTP error from the provider surfaces as a classified exception that never contains the key.</summary>
    [Fact]
    public async Task Provider_errors_surface_as_classified_exceptions_without_the_key()
    {
        var handler = new CapturingHandler("""{"error":{"message":"Incorrect API key provided"}}""", HttpStatusCode.Unauthorized);

        var ex = await Assert.ThrowsAsync<AiProviderException>(() =>
            new OpenAiLlmClient(Http(handler)).CompleteAsync(new LlmRequest("s", "u", false, 10, "v"), "m", CancellationToken.None));

        Assert.False(ex.Transient);
        Assert.DoesNotContain("sk-test", ex.Message);
    }
}
