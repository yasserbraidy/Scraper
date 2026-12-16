using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Application.Common;

/// <param name="Truncated">The model hit its output limit: the text is cut off and was not cached.</param>
public sealed record CompletionResult(string Text, bool CacheHit, string Model, bool Truncated = false);

/// <summary>
/// The only way application code calls a model. It applies, in one place, the rules every call must follow: model name from
/// configuration, cache by content hash, the monthly budget guard, the shared provider rate limit, and one usage row per call
/// (cache hits are recorded with zero cost and the tokens they saved).
/// </summary>
public sealed class AiGateway(
    ILlmClient llm,
    IEmbeddingClient embeddings,
    IAiCache cache,
    IAiUsageRecorder usage,
    IDomainRateLimiter limiter,
    IOptions<AiOptions> options,
    TimeProvider clock,
    ILogger<AiGateway> logger)
{
    private const string LimiterHost = "ai-provider";
    private AiOptions Options => options.Value;

    /// <summary>Embeds the texts (same order out as in). Cached texts never reach the provider.</summary>
    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, AiPurpose purpose, Guid? jobId, CancellationToken ct)
    {
        var o = Options;
        var model = o.EmbeddingModel;
        var dimensions = o.EmbeddingDimensions > 0 ? o.EmbeddingDimensions : (int?)null;
        var keys = texts.Select(t => AiCacheKey.ForEmbedding(model, dimensions, t)).ToList();
        var cached = await cache.GetManyAsync(keys.Distinct().ToList(), ct);
        var vectors = new float[texts.Count][];

        var missing = new List<int>();
        for (var i = 0; i < texts.Count; i++)
        {
            if (cached.TryGetValue(keys[i], out var hit))
            {
                vectors[i] = JsonSerializer.Deserialize<float[]>(hit.Payload) ?? [];
                await usage.RecordAsync(
                    AiUsage.Create(clock.GetUtcNow(), AiOperation.Embed, purpose, model, hit.InputTokens, 0, 0m, true, keys[i], jobId, 0), ct);
            }
            else
            {
                missing.Add(i);
            }
        }

        // The same text twice in one request is embedded once.
        var firstByKey = new Dictionary<string, int>();
        var unique = new List<int>();
        foreach (var i in missing)
        {
            if (firstByKey.TryAdd(keys[i], i))
            {
                unique.Add(i);
            }
        }

        foreach (var batch in unique.Chunk(Math.Max(1, o.EmbeddingBatchSize)))
        {
            await GuardAsync(ct);
            var inputs = batch.Select(i => texts[i]).ToList();
            var sw = Stopwatch.StartNew();
            EmbeddingResult result;
            try
            {
                result = await embeddings.EmbedAsync(inputs, model, dimensions, ct);
            }
            catch (AiProviderException ex)
            {
                await usage.RecordAsync(
                    AiUsage.Create(clock.GetUtcNow(), AiOperation.Embed, purpose, model, 0, 0, 0m, false, AiCacheKey.Hash(batch.Select(i => keys[i]).ToArray()), jobId, (int)sw.ElapsedMilliseconds, ex.Message), ct);
                throw;
            }

            if (result.Vectors.Count != inputs.Count)
            {
                throw new AiProviderException($"The embedding model returned {result.Vectors.Count} vectors for {inputs.Count} inputs.", transient: false);
            }

            var cost = PriceOrWarn(result.Model, result.InputTokens, 0);
            var perText = Math.Max(1, result.InputTokens / Math.Max(1, inputs.Count));
            for (var n = 0; n < batch.Length; n++)
            {
                var i = batch[n];
                vectors[i] = result.Vectors[n];
                await cache.AddIfAbsentAsync(
                    AiCacheEntry.Create(keys[i], AiOperation.Embed, model, JsonSerializer.Serialize(result.Vectors[n]), perText, 0, clock.GetUtcNow()), ct);
            }

            await usage.RecordAsync(
                AiUsage.Create(clock.GetUtcNow(), AiOperation.Embed, purpose, result.Model, result.InputTokens, 0, cost, false,
                    AiCacheKey.Hash(batch.Select(i => keys[i]).ToArray()), jobId, (int)sw.ElapsedMilliseconds), ct);
        }

        foreach (var i in missing.Where(i => vectors[i] is null))
        {
            vectors[i] = vectors[firstByKey[keys[i]]];
        }

        return vectors;
    }

    /// <summary>One chat completion, cached by (model, prompt version, prompts).</summary>
    public async Task<CompletionResult> CompleteAsync(LlmRequest request, LlmRole role, AiPurpose purpose, Guid? jobId, CancellationToken ct)
    {
        var model = Options.ModelFor(role);
        var key = AiCacheKey.ForCompletion(model, request.PromptVersion, request.System, request.User, request.JsonOutput);

        var hit = await cache.GetAsync(key, ct);
        if (hit is not null)
        {
            await usage.RecordAsync(
                AiUsage.Create(clock.GetUtcNow(), AiOperation.Chat, purpose, model, hit.InputTokens, hit.OutputTokens, 0m, true, key, jobId, 0), ct);
            return new CompletionResult(AiCachePayload.Unwrap(hit.Payload), true, model);
        }

        await GuardAsync(ct);
        var sw = Stopwatch.StartNew();
        LlmResponse response;
        try
        {
            response = await llm.CompleteAsync(request, model, ct);
        }
        catch (AiProviderException ex)
        {
            await usage.RecordAsync(
                AiUsage.Create(clock.GetUtcNow(), AiOperation.Chat, purpose, model, 0, 0, 0m, false, key, jobId, (int)sw.ElapsedMilliseconds, ex.Message), ct);
            throw;
        }

        var cost = PriceOrWarn(response.Model, response.InputTokens, response.OutputTokens);
        if (!response.Truncated)
        {
            // A reply cut off at the output limit is never cached: the same question would return the broken text for ever, even after the limit is raised.
            await cache.AddIfAbsentAsync(
                AiCacheEntry.Create(key, AiOperation.Chat, model, AiCachePayload.Wrap(response.Text), response.InputTokens, response.OutputTokens, clock.GetUtcNow()), ct);
        }

        await usage.RecordAsync(
            AiUsage.Create(clock.GetUtcNow(), AiOperation.Chat, purpose, response.Model, response.InputTokens, response.OutputTokens, cost, false, key, jobId, (int)sw.ElapsedMilliseconds), ct);
        return new CompletionResult(response.Text, false, response.Model, response.Truncated);
    }

    private decimal PriceOrWarn(string model, int inputTokens, int outputTokens)
    {
        var cost = AiCost.TryCompute(Options, model, inputTokens, outputTokens);
        if (cost is null)
        {
            logger.LogWarning("No price configured for model {Model}; the call is recorded with zero cost", model);
        }

        return cost ?? 0m;
    }

    /// <summary>Refuses to spend past the monthly budget and waits for the shared provider rate limit.</summary>
    private async Task GuardAsync(CancellationToken ct)
    {
        var o = Options;
        if (o.MonthlyBudgetUsd > 0)
        {
            var now = clock.GetUtcNow();
            var spent = await usage.GetSpendSinceAsync(new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero), ct);
            if (spent >= o.MonthlyBudgetUsd)
            {
                throw new AiProviderException($"The monthly AI budget of {o.MonthlyBudgetUsd:0.00} USD is used up ({spent:0.0000} USD spent).", transient: false);
            }
        }

        if (o.RequestsPerMinute <= 0)
        {
            return;
        }

        TimeSpan wait = TimeSpan.Zero;
        for (var tries = 0; tries < 6; tries++)
        {
            wait = await limiter.TryAcquireAsync(LimiterHost, o.RequestsPerMinute / 60.0, ct);
            if (wait <= TimeSpan.Zero)
            {
                return;
            }

            await Task.Delay(wait < TimeSpan.FromSeconds(10) ? wait : TimeSpan.FromSeconds(10), ct);
        }

        throw new AiProviderException("The provider rate limit is exhausted; retrying later.", transient: true, retryAfter: wait);
    }
}
