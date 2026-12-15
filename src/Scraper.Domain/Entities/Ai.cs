using Scraper.Domain.Common;
using Scraper.Domain.Enums;

namespace Scraper.Domain.Entities;

/// <summary>
/// One cached model result, keyed by a hash of (model, prompt version, input). The payload is the embedding vector or the
/// completion text as JSON. A hit means the same content is never embedded or extracted twice.
/// </summary>
public sealed class AiCacheEntry
{
    private AiCacheEntry() { }

    public string Key { get; private set; } = string.Empty;
    public AiOperation Operation { get; private set; }
    public string Model { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public int InputTokens { get; private set; }
    public int OutputTokens { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static AiCacheEntry Create(string key, AiOperation operation, string model, string payload, int inputTokens, int outputTokens, DateTimeOffset now) => new()
    {
        Key = key,
        Operation = operation,
        Model = model,
        Payload = payload,
        InputTokens = inputTokens,
        OutputTokens = outputTokens,
        CreatedAt = now
    };
}

/// <summary>One model call (or cache hit) with its token counts and cost, so the total cost of indexing can be reported.</summary>
public sealed class AiUsage : Entity
{
    private AiUsage() { }

    public DateTimeOffset At { get; private set; }
    public AiOperation Operation { get; private set; }
    public AiPurpose Purpose { get; private set; }
    public string Model { get; private set; } = string.Empty;
    public int InputTokens { get; private set; }
    public int OutputTokens { get; private set; }
    public decimal CostUsd { get; private set; }
    public bool CacheHit { get; private set; }
    public string ContentHash { get; private set; } = string.Empty;
    public Guid? JobId { get; private set; }
    public int LatencyMs { get; private set; }
    public string? Error { get; private set; }

    public static AiUsage Create(
        DateTimeOffset at, AiOperation operation, AiPurpose purpose, string model, int inputTokens, int outputTokens,
        decimal costUsd, bool cacheHit, string contentHash, Guid? jobId, int latencyMs, string? error = null) => new()
        {
            At = at,
            Operation = operation,
            Purpose = purpose,
            Model = model,
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            CostUsd = costUsd,
            CacheHit = cacheHit,
            ContentHash = contentHash,
            JobId = jobId,
            LatencyMs = latencyMs,
            Error = error
        };
}

/// <summary>An AI job that used up its attempts (or failed permanently). The queue copy is only an audit trail.</summary>
public sealed class AiDeadLetter : Entity
{
    private AiDeadLetter() { }

    public AiJobType JobType { get; private set; }
    public string Payload { get; private set; } = string.Empty;
    public string JobKey { get; private set; } = string.Empty;
    public int Attempts { get; private set; }
    public string LastError { get; private set; } = string.Empty;
    public AiDeadLetterStatus Status { get; private set; }
    public DateTimeOffset FailedAt { get; private set; }
    public DateTimeOffset? RetriedAt { get; private set; }

    public static AiDeadLetter Create(AiJobType type, string jobKey, string payload, int attempts, string error, DateTimeOffset now) => new()
    {
        JobType = type,
        JobKey = jobKey,
        Payload = payload,
        Attempts = attempts,
        LastError = error,
        Status = AiDeadLetterStatus.Dead,
        FailedAt = now
    };

    /// <summary>Idempotent: the same dying job processed twice updates the one row.</summary>
    public void Record(int attempts, string error, DateTimeOffset now)
    {
        Attempts = attempts;
        LastError = error;
        Status = AiDeadLetterStatus.Dead;
        FailedAt = now;
        RetriedAt = null;
    }

    public void MarkRetried(DateTimeOffset now)
    {
        Status = AiDeadLetterStatus.Retried;
        RetriedAt = now;
    }
}
