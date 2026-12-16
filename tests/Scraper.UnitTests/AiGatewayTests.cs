using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Domain.Enums;

namespace Scraper.UnitTests;

public class AiGatewayTests
{
    private static AiOptions Options(decimal budget = 0) => new()
    {
        EmbeddingModel = "embed-x",
        EmbeddingDimensions = 8,
        ChatModel = "chat-x",
        ExtractionModel = "extract-x",
        JudgeModel = "judge-x",
        EmbeddingBatchSize = 2,
        MonthlyBudgetUsd = budget,
        Prices =
        {
            ["embed-x"] = new ModelPrice { InputPerMillion = 1m },
            ["chat-x"] = new ModelPrice { InputPerMillion = 1m, OutputPerMillion = 2m },
            ["extract-x"] = new ModelPrice { InputPerMillion = 1m, OutputPerMillion = 2m }
        }
    };

    private sealed record Rig(AiGateway Gateway, FakeEmbeddingClient Embeddings, FakeLlmClient Llm, InMemoryAiCache Cache, InMemoryAiUsage Usage);

    private static Rig Build(AiOptions? options = null)
    {
        var embeddings = new FakeEmbeddingClient();
        var llm = new FakeLlmClient();
        var cache = new InMemoryAiCache();
        var usage = new InMemoryAiUsage();
        var gateway = new AiGateway(llm, embeddings, cache, usage, new AlwaysAllowLimiter(), Microsoft.Extensions.Options.Options.Create(options ?? Options()), TimeProvider.System, NullLogger<AiGateway>.Instance);
        return new Rig(gateway, embeddings, llm, cache, usage);
    }

    /// <summary>The same text embedded twice costs one provider call: the second request is served from the content-hash cache.</summary>
    [Fact]
    public async Task Unchanged_content_is_embedded_only_once()
    {
        var rig = Build();

        await rig.Gateway.EmbedAsync(["alpha", "beta"], AiPurpose.Index, null, CancellationToken.None);
        await rig.Gateway.EmbedAsync(["alpha", "beta"], AiPurpose.Index, null, CancellationToken.None);

        Assert.Single(rig.Embeddings.Calls);
        Assert.Equal(2, rig.Usage.Rows.Count(r => r.CacheHit));
    }

    /// <summary>A chat reply cut off at the output limit is returned as truncated and is not cached, so asking again after the limit is raised calls the model again instead of returning the broken text.</summary>
    [Fact]
    public async Task A_truncated_completion_is_not_cached()
    {
        var rig = Build();
        rig.Llm.Truncated = true;
        var request = new LlmRequest("system", "user", JsonOutput: true, 10, "ask.v1");

        var first = await rig.Gateway.CompleteAsync(request, LlmRole.Chat, AiPurpose.Ask, null, CancellationToken.None);
        var second = await rig.Gateway.CompleteAsync(request, LlmRole.Chat, AiPurpose.Ask, null, CancellationToken.None);

        Assert.True(first.Truncated);
        Assert.False(second.CacheHit);
        Assert.Equal(2, rig.Llm.Calls);
        Assert.Empty(rig.Cache.Entries);
    }

    /// <summary>A cache hit is recorded as a call with zero cost, so real spend and avoided spend can be told apart.</summary>
    [Fact]
    public async Task Cache_hits_are_recorded_with_zero_cost_and_real_calls_with_cost()
    {
        var rig = Build();

        await rig.Gateway.EmbedAsync(["alpha"], AiPurpose.Index, null, CancellationToken.None);
        await rig.Gateway.EmbedAsync(["alpha"], AiPurpose.Index, null, CancellationToken.None);

        var real = Assert.Single(rig.Usage.Rows, r => !r.CacheHit);
        var hit = Assert.Single(rig.Usage.Rows, r => r.CacheHit);
        Assert.Equal(5m / 1_000_000m, real.CostUsd);
        Assert.Equal(0m, hit.CostUsd);
        Assert.True(hit.InputTokens > 0);
    }

    /// <summary>Model name and dimension come from configuration, not from code.</summary>
    [Fact]
    public async Task Model_and_dimensions_come_from_configuration()
    {
        var rig = Build();

        await rig.Gateway.EmbedAsync(["alpha"], AiPurpose.Index, null, CancellationToken.None);
        await rig.Gateway.CompleteAsync(new LlmRequest("s", "u", false, 10, "v1"), LlmRole.Extraction, AiPurpose.Extract, null, CancellationToken.None);

        Assert.Equal("embed-x", rig.Embeddings.LastModel);
        Assert.Equal(8, rig.Embeddings.LastDimensions);
        Assert.Equal("extract-x", rig.Llm.LastModel);
    }

    /// <summary>Identical texts inside one request are sent once, and every position still gets its vector in order.</summary>
    [Fact]
    public async Task Duplicate_texts_in_one_request_are_embedded_once_and_keep_their_order()
    {
        var rig = Build();

        var vectors = await rig.Gateway.EmbedAsync(["aa", "bbbb", "aa"], AiPurpose.Index, null, CancellationToken.None);

        Assert.Equal(3, vectors.Count);
        Assert.Equal(2f, vectors[0][0]);
        Assert.Equal(4f, vectors[1][0]);
        Assert.Equal(vectors[0], vectors[2]);
        Assert.Equal(2, rig.Embeddings.Calls.Sum(c => c.Count));
    }

    /// <summary>Texts are sent in batches of the configured size.</summary>
    [Fact]
    public async Task Embeddings_are_batched_by_the_configured_size()
    {
        var rig = Build();

        await rig.Gateway.EmbedAsync(["a", "b", "c", "d", "e"], AiPurpose.Index, null, CancellationToken.None);

        Assert.Equal([2, 2, 1], rig.Embeddings.Calls.Select(c => c.Count));
    }

    /// <summary>The same prompt at the same prompt version is answered from the cache; a new prompt version is a new key.</summary>
    [Fact]
    public async Task Completions_are_cached_by_prompt_version()
    {
        var rig = Build();
        var v1 = new LlmRequest("sys", "user", true, 50, "extract.v1");

        var first = await rig.Gateway.CompleteAsync(v1, LlmRole.Extraction, AiPurpose.Extract, null, CancellationToken.None);
        var second = await rig.Gateway.CompleteAsync(v1, LlmRole.Extraction, AiPurpose.Extract, null, CancellationToken.None);
        await rig.Gateway.CompleteAsync(v1 with { PromptVersion = "extract.v2" }, LlmRole.Extraction, AiPurpose.Extract, null, CancellationToken.None);

        Assert.False(first.CacheHit);
        Assert.True(second.CacheHit);
        Assert.Equal(2, rig.Llm.Calls);
    }

    /// <summary>Once this month's spend reaches the budget, no further provider call is made and the failure is permanent.</summary>
    [Fact]
    public async Task The_monthly_budget_stops_further_calls()
    {
        var rig = Build(Options(budget: 0.000001m));
        await rig.Gateway.CompleteAsync(new LlmRequest("s", "one", false, 10, "v"), LlmRole.Chat, AiPurpose.Ask, null, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<AiProviderException>(() =>
            rig.Gateway.CompleteAsync(new LlmRequest("s", "two", false, 10, "v"), LlmRole.Chat, AiPurpose.Ask, null, CancellationToken.None));

        Assert.False(ex.Transient);
        Assert.Equal(1, rig.Llm.Calls);
    }

    /// <summary>A failed provider call is recorded with its error and zero cost, then the failure propagates to the job.</summary>
    [Fact]
    public async Task A_failed_call_is_recorded_with_its_error()
    {
        var rig = Build();
        rig.Llm.Throw = new AiProviderException("boom", transient: true);

        await Assert.ThrowsAsync<AiProviderException>(() =>
            rig.Gateway.CompleteAsync(new LlmRequest("s", "u", false, 10, "v"), LlmRole.Chat, AiPurpose.Ask, null, CancellationToken.None));

        var row = Assert.Single(rig.Usage.Rows);
        Assert.Equal("boom", row.Error);
        Assert.Equal(0m, row.CostUsd);
    }

    /// <summary>The cache key changes with the model, the dimension and the prompt version, and is stable for equal input.</summary>
    [Fact]
    public void Cache_keys_depend_on_everything_that_changes_the_answer()
    {
        var baseKey = AiCacheKey.ForEmbedding("m", 8, "text");

        Assert.Equal(baseKey, AiCacheKey.ForEmbedding("m", 8, "text"));
        Assert.NotEqual(baseKey, AiCacheKey.ForEmbedding("m2", 8, "text"));
        Assert.NotEqual(baseKey, AiCacheKey.ForEmbedding("m", 16, "text"));
        Assert.NotEqual(AiCacheKey.Hash("ab", "c"), AiCacheKey.Hash("a", "bc"));
        Assert.Equal(64, baseKey.Length);
    }

    /// <summary>Cost is tokens times the configured price per million; a model without a price has no cost figure.</summary>
    [Fact]
    public void Cost_is_computed_from_configured_prices()
    {
        var options = Options();

        Assert.Equal(1_000m * 1m / 1_000_000m + 500m * 2m / 1_000_000m, AiCost.TryCompute(options, "chat-x", 1_000, 500));
        Assert.Null(AiCost.TryCompute(options, "unknown-model", 1_000, 500));
    }

    /// <summary>A provider that answers with a dated snapshot name still gets the configured price, not zero cost.</summary>
    [Fact]
    public async Task A_dated_model_name_in_the_reply_is_priced_like_the_configured_model()
    {
        var rig = Build();
        rig.Llm.ModelSuffix = "-2024-07-18";

        await rig.Gateway.CompleteAsync(new LlmRequest("s", "u", false, 100, "v1"), LlmRole.Chat, AiPurpose.Ask, null, CancellationToken.None);

        Assert.Equal(1000m * 1m / 1_000_000m + 200m * 2m / 1_000_000m, rig.Usage.Rows.Single().CostUsd);
        Assert.NotNull(AiCost.FindPrice(Options(), "chat-x-2024-07-18"));
        Assert.Null(AiCost.FindPrice(Options(), "chat-xyz"));
        Assert.Null(AiCost.FindPrice(Options(), "other-2024"));
    }

    /// <summary>The longest configured name wins when two are a prefix of the reply's model name.</summary>
    [Fact]
    public void The_most_specific_configured_price_is_used()
    {
        var options = Options();
        options.Prices["chat-x-mini"] = new ModelPrice { InputPerMillion = 9m };

        Assert.Equal(9m, AiCost.FindPrice(options, "chat-x-mini-2024-01-01")!.InputPerMillion);
        Assert.Equal(1m, AiCost.FindPrice(options, "chat-x-2024-01-01")!.InputPerMillion);
    }

    /// <summary>Text that is not valid JSON (a reply cut off at the token limit) is wrapped for the jsonb cache column, and unwrapped unchanged; valid JSON is stored as it is.</summary>
    [Fact]
    public void Cache_payloads_that_are_not_json_survive_a_round_trip()
    {
        const string cutOff = "{\"nodes\": [{\"ref\": \"n1\", \"type\": \"Sk";
        var wrapped = AiCachePayload.Wrap(cutOff);

        using var doc = System.Text.Json.JsonDocument.Parse(wrapped); // valid JSON now
        Assert.Equal(cutOff, AiCachePayload.Unwrap(wrapped));
        Assert.Equal("{\"a\":1}", AiCachePayload.Wrap("{\"a\":1}"));
        Assert.Equal("{\"a\":1}", AiCachePayload.Unwrap("{\"a\":1}"));
        Assert.Equal("plain text", AiCachePayload.Unwrap(AiCachePayload.Wrap("plain text")));
        const string looksWrapped = "{\"$raw\":\"x\"}";
        Assert.Equal(looksWrapped, AiCachePayload.Unwrap(AiCachePayload.Wrap(looksWrapped)));
    }

    /// <summary>A reply that is not JSON is cached in wrapped form and the second call returns the identical text from the cache.</summary>
    [Fact]
    public async Task A_non_json_reply_is_cached_and_served_back_unchanged()
    {
        var rig = Build();
        rig.Llm.Reply = "{\"truncated\": [1, 2";
        var request = new LlmRequest("s", "u", true, 100, "v1");

        var first = await rig.Gateway.CompleteAsync(request, LlmRole.Chat, AiPurpose.Ask, null, CancellationToken.None);
        var second = await rig.Gateway.CompleteAsync(request, LlmRole.Chat, AiPurpose.Ask, null, CancellationToken.None);

        Assert.Equal(1, rig.Llm.Calls);
        Assert.True(second.CacheHit);
        Assert.Equal(first.Text, second.Text);
        using var doc = System.Text.Json.JsonDocument.Parse(rig.Cache.Entries.Values.Single().Payload);
    }
}
