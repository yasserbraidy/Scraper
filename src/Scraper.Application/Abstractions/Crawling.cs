using Scraper.Application.Sites;
using Scraper.Domain.Common;
using Scraper.Domain.Documents;
using Scraper.Domain.Enums;

namespace Scraper.Application.Abstractions;

/// <summary>
/// The unit of work on the queue: one URL of one crawl. <see cref="Attempt"/> is the number of failed attempts so
/// far, carried in the message so a retry survives any worker.
/// </summary>
public sealed record CrawlJob(Guid CrawlId, string SiteKey, string Url, string UrlHash, int Depth, int Attempt)
{
    public CrawlJob NextAttempt() => this with { Attempt = Attempt + 1 };
}

public sealed record QueueStats(int Ready, int Retrying, int DeadLettered, int Consumers);

public interface IJobQueue
{
    Task PublishAsync(CrawlJob job, CancellationToken ct);

    /// <summary>Publishes the job to a delay queue that returns it to the main queue after (at least) <paramref name="delay"/>.</summary>
    Task ScheduleAsync(CrawlJob job, TimeSpan delay, CancellationToken ct);

    Task SendToDeadLetterAsync(CrawlJob job, string error, CancellationToken ct);
    Task<QueueStats> GetStatsAsync(CancellationToken ct);
}

public enum AdmitResult { Admitted, AlreadySeen, LimitReached }

/// <summary>The "seen" set shared by every worker, with the crawl's page budget enforced atomically.</summary>
public interface ISeenUrlStore
{
    Task<AdmitResult> TryAdmitAsync(Guid crawlId, string urlHash, int maxPages, CancellationToken ct);
}

public interface IDomainRateLimiter
{
    /// <summary>
    /// Token bucket shared by all workers. Returns <see cref="TimeSpan.Zero"/> and consumes a token when the request
    /// may go now; otherwise returns how long to wait (nothing is consumed).
    /// </summary>
    Task<TimeSpan> TryAcquireAsync(string host, double requestsPerSecond, CancellationToken ct);

    /// <summary>Pause every worker's requests to <paramref name="host"/> (after a 429/503 with Retry-After).</summary>
    Task PenalizeAsync(string host, TimeSpan duration, CancellationToken ct);
}

public sealed record RobotsDecision(bool Allowed, double? CrawlDelaySeconds);

public interface IRobotsService
{
    /// <summary>Failure result when robots.txt could not be obtained (the caller retries later).</summary>
    Task<Result<RobotsDecision>> CheckAsync(Uri url, CancellationToken ct);
}

public sealed record FetchRequest(Uri Url, SiteDefinition Site, string? ETag, string? LastModified);

public enum FetchFailure { None, Timeout, Network }

public sealed record FetchResult(
    int StatusCode,
    FetchFailure Failure,
    string? Html,
    string? ContentType,
    string? ETag,
    string? LastModified,
    TimeSpan? RetryAfter,
    int DurationMs,
    string? FinalUrl,
    string? ErrorMessage)
{
    public bool IsSuccess => Failure == FetchFailure.None && StatusCode is >= 200 and < 300;
    public bool IsNotModified => StatusCode == 304;
    public bool IsThrottled => StatusCode is 429 or 503;
    public bool IsTransient => Failure != FetchFailure.None || StatusCode is 408 or 429 or >= 500;
    public bool IsGone => StatusCode is 404 or 410;
}

public interface IPageFetcher
{
    FetchMode Mode { get; }
    Task<FetchResult> FetchAsync(FetchRequest request, CancellationToken ct);
}

public interface IPageFetcherResolver
{
    IPageFetcher For(FetchMode mode);
}

/// <summary>Turns raw HTML into a structured, cleaned document (no regex, no AI: selectors and rules).</summary>
public interface IDocumentParser
{
    ParsedDocument Parse(string html, Uri url, SiteDefinition site);
}

public sealed record WorkerInfo(string WorkerId, string Host, int Concurrency, long JobsProcessed, DateTimeOffset StartedAt);
public sealed record ActiveWorker(string WorkerId, string Host, int Concurrency, long JobsProcessed, DateTimeOffset StartedAt, DateTimeOffset LastSeen);

public interface IWorkerRegistry
{
    Task HeartbeatAsync(WorkerInfo info, CancellationToken ct);
    Task<IReadOnlyList<ActiveWorker>> GetActiveAsync(CancellationToken ct);
}

public interface IDistributedLock
{
    /// <summary>Returns a handle that releases the lock when disposed, or null when someone else holds it.</summary>
    Task<IAsyncDisposable?> TryAcquireAsync(string key, TimeSpan ttl, CancellationToken ct);
}

public interface IDependencyHealth
{
    Task<IReadOnlyDictionary<string, bool>> CheckAsync(CancellationToken ct);
}
