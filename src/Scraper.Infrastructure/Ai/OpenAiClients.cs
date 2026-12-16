using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;

namespace Scraper.Infrastructure.Ai;

/// <summary>
/// Reads the provider key from the process environment only (OPENAI_API_KEY): never from configuration files, never logged.
/// A missing key is a permanent failure of the job with a clear message, not a crash of the host.
/// </summary>
public sealed class OpenAiKeyProvider(Func<string?>? read = null)
{
    public const string VariableName = "OPENAI_API_KEY";
    private readonly Func<string?> _read = read ?? (() => Environment.GetEnvironmentVariable(VariableName));

    public string Get()
    {
        var key = _read();
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new AiProviderException($"{VariableName} is not set in the environment.", transient: false);
        }

        return key.Trim();
    }
}

/// <summary>Shared HTTP plumbing and error classification for the OpenAI implementations.</summary>
public sealed class OpenAiHttp(IHttpClientFactory factory, OpenAiKeyProvider keys, IOptions<AiOptions> options)
{
    public const string HttpClientName = "openai";

    /// <summary>POSTs JSON to <c>{BaseUrl}/{path}</c> and returns the parsed response, or throws a classified <see cref="AiProviderException"/>.</summary>
    public async Task<JsonNode> PostAsync(string path, JsonNode body, CancellationToken ct)
    {
        var o = options.Value;
        var client = factory.CreateClient(HttpClientName);
        client.Timeout = TimeSpan.FromSeconds(Math.Max(5, o.RequestTimeoutSeconds));
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{o.BaseUrl.TrimEnd('/')}/{path}")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", keys.Get());

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, ct);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new AiProviderException("The model request timed out.", transient: true, inner: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new AiProviderException($"Network error calling the model: {ex.Message}", transient: true, inner: ex);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode)
            {
                return JsonNode.Parse(text) ?? throw new AiProviderException("The model returned an empty body.", transient: true);
            }

            throw Classify(response.StatusCode, response.Headers.RetryAfter, text);
        }
    }

    /// <summary>429 and 5xx are transient (Retry-After honoured); a quota error, 4xx and auth errors are permanent. The key is never included.</summary>
    public static AiProviderException Classify(HttpStatusCode status, RetryConditionHeaderValue? retryAfter, string body)
    {
        var message = ExtractMessage(body);
        var delay = retryAfter?.Delta ?? (retryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : null);
        var quota = body.Contains("insufficient_quota", StringComparison.OrdinalIgnoreCase);

        if (status == HttpStatusCode.TooManyRequests && !quota)
        {
            return new AiProviderException($"Rate limited by the model provider (429): {message}", transient: true, retryAfter: delay);
        }

        if ((int)status >= 500 || status == HttpStatusCode.RequestTimeout)
        {
            return new AiProviderException($"Model provider error {(int)status}: {message}", transient: true, retryAfter: delay);
        }

        return new AiProviderException($"Model request rejected ({(int)status}): {message}", transient: false);
    }

    private static string ExtractMessage(string body)
    {
        try
        {
            return JsonNode.Parse(body)?["error"]?["message"]?.GetValue<string>() ?? Truncate(body);
        }
        catch (JsonException)
        {
            return Truncate(body);
        }
    }

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300];
}

/// <summary><see cref="ILlmClient"/> for the OpenAI chat completions API.</summary>
public sealed class OpenAiLlmClient(OpenAiHttp http) : ILlmClient
{
    public async Task<LlmResponse> CompleteAsync(LlmRequest request, string model, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = request.System },
                new JsonObject { ["role"] = "user", ["content"] = request.User }),
            ["max_completion_tokens"] = request.MaxOutputTokens
        };
        if (request.JsonSchema is not null)
        {
            body["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject
                {
                    ["name"] = request.SchemaName,
                    ["strict"] = true,
                    ["schema"] = JsonNode.Parse(request.JsonSchema)
                }
            };
        }
        else if (request.JsonOutput)
        {
            body["response_format"] = new JsonObject { ["type"] = "json_object" };
        }

        var json = await http.PostAsync("chat/completions", body, ct);
        var content = json["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
        if (content is null)
        {
            throw new AiProviderException("The model returned no message content.", transient: true);
        }

        return new LlmResponse(
            content,
            json["usage"]?["prompt_tokens"]?.GetValue<int>() ?? 0,
            json["usage"]?["completion_tokens"]?.GetValue<int>() ?? 0,
            json["model"]?.GetValue<string>() ?? model,
            Truncated: json["choices"]?[0]?["finish_reason"]?.GetValue<string>() == "length");
    }
}

/// <summary><see cref="IEmbeddingClient"/> for the OpenAI embeddings API.</summary>
public sealed class OpenAiEmbeddingClient(OpenAiHttp http) : IEmbeddingClient
{
    public async Task<EmbeddingResult> EmbedAsync(IReadOnlyList<string> inputs, string model, int? dimensions, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["input"] = new JsonArray(inputs.Select(i => (JsonNode?)JsonValue.Create(i)).ToArray()),
            ["encoding_format"] = "float"
        };
        if (dimensions is { } d)
        {
            body["dimensions"] = d;
        }

        var json = await http.PostAsync("embeddings", body, ct);
        var data = json["data"]?.AsArray() ?? throw new AiProviderException("The embeddings response has no data.", transient: true);
        var vectors = data
            .OrderBy(item => item?["index"]?.GetValue<int>() ?? 0)
            .Select(item => item!["embedding"]!.AsArray().Select(v => v!.GetValue<float>()).ToArray())
            .ToList();

        return new EmbeddingResult(vectors, json["usage"]?["prompt_tokens"]?.GetValue<int>() ?? json["usage"]?["total_tokens"]?.GetValue<int>() ?? 0, json["model"]?.GetValue<string>() ?? model);
    }
}
