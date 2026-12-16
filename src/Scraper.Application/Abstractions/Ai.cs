using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Application.Abstractions;

/// <summary>Which configured model a chat call uses. The model names live in configuration, never in code.</summary>
public enum LlmRole { Chat, Extraction, Judge }

/// <param name="System">System prompt.</param>
/// <param name="User">User prompt (the content that varies).</param>
/// <param name="JsonOutput">Ask the model for a single JSON object; the caller still validates it.</param>
/// <param name="MaxOutputTokens">Upper bound on the answer length.</param>
/// <param name="PromptVersion">Version of the prompt template; part of the cache key.</param>
/// <param name="JsonSchema">When set, the provider is asked for structured output that must match this JSON schema exactly (strict mode); the schema belongs to the prompt version.</param>
public sealed record LlmRequest(string System, string User, bool JsonOutput, int MaxOutputTokens, string PromptVersion, string? JsonSchema = null, string SchemaName = "output");

/// <param name="Truncated">The provider stopped because the output limit was reached, so <paramref name="Text"/> is cut off (a JSON answer is then incomplete).</param>
public sealed record LlmResponse(string Text, int InputTokens, int OutputTokens, string Model, bool Truncated = false);

public sealed record EmbeddingResult(IReadOnlyList<float[]> Vectors, int InputTokens, string Model);

/// <summary>A model call failed. <see cref="Transient"/> failures are retried with backoff; the rest go to the dead-letter queue.</summary>
public sealed class AiProviderException(string message, bool transient, TimeSpan? retryAfter = null, Exception? inner = null)
    : Exception(message, inner)
{
    public bool Transient { get; } = transient;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

/// <summary>The single seam for chat completions. Swap the implementation to change provider; nothing else knows the vendor.</summary>
public interface ILlmClient
{
    /// <exception cref="AiProviderException">The call failed.</exception>
    Task<LlmResponse> CompleteAsync(LlmRequest request, string model, CancellationToken ct);
}

/// <summary>The single seam for embeddings.</summary>
public interface IEmbeddingClient
{
    /// <exception cref="AiProviderException">The call failed.</exception>
    Task<EmbeddingResult> EmbedAsync(IReadOnlyList<string> inputs, string model, int? dimensions, CancellationToken ct);
}

public interface IAiCache
{
    Task<AiCacheEntry?> GetAsync(string key, CancellationToken ct);
    Task<IReadOnlyDictionary<string, AiCacheEntry>> GetManyAsync(IReadOnlyCollection<string> keys, CancellationToken ct);

    /// <summary>Insert unless the key exists (two workers computing the same content is harmless).</summary>
    Task AddIfAbsentAsync(AiCacheEntry entry, CancellationToken ct);
}

public sealed record AiSpend(decimal CostUsd, long Calls, long CacheHits, long InputTokens, long OutputTokens);

public interface IAiUsageRecorder
{
    Task RecordAsync(AiUsage usage, CancellationToken ct);
    Task<decimal> GetSpendSinceAsync(DateTimeOffset since, CancellationToken ct);
}

/// <summary>A unit of queued model work for one page version. Retries carry the attempt count in the message.</summary>
public sealed record AiJob(AiJobType Type, Guid PageVersionId, Guid JobId, int Attempt)
{
    public string Key => $"{Type}:{PageVersionId:N}";
    public AiJob NextAttempt() => this with { Attempt = Attempt + 1 };
    public static AiJob Create(AiJobType type, Guid pageVersionId) => new(type, pageVersionId, Guid.NewGuid(), 0);
}

public interface IAiJobQueue
{
    Task PublishAsync(AiJob job, CancellationToken ct);
    Task ScheduleAsync(AiJob job, TimeSpan delay, CancellationToken ct);
    Task SendToDeadLetterAsync(AiJob job, string error, CancellationToken ct);
}

/// <summary>Handles one kind of AI job. Throw <see cref="AiProviderException"/> for model failures; anything else is retried as transient.</summary>
public interface IAiJobHandler
{
    AiJobType Type { get; }
    Task HandleAsync(AiJob job, CancellationToken ct);
}

public interface IAiDeadLetterRepository
{
    Task<AiDeadLetter?> GetByKeyAsync(string jobKey, CancellationToken ct);

    /// <summary>Of these job keys, the ones that sit in the dead-letter table (still dead, not retried). The reconciler does not queue them again.</summary>
    Task<IReadOnlySet<string>> GetDeadKeysAsync(IReadOnlyCollection<string> jobKeys, CancellationToken ct);
    Task AddAsync(AiDeadLetter job, CancellationToken ct);
}
