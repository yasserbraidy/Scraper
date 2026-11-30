using Scraper.Domain.Common;
using Scraper.Domain.Enums;

namespace Scraper.Domain.Entities;

/// <summary>One run of the crawler over one site (full or incremental).</summary>
public sealed class Crawl : Entity
{
    private Crawl() { }

    public string SiteKey { get; private set; } = string.Empty;
    public CrawlMode Mode { get; private set; }
    public CrawlStatus Status { get; private set; }
    public int MaxPages { get; private set; }
    public int MaxDepth { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>True when the page limit stopped discovery, so absent pages must not be declared removed.</summary>
    public bool LimitReached { get; private set; }

    public static Crawl Start(string siteKey, CrawlMode mode, int maxPages, int maxDepth, Guid? userId, DateTimeOffset now) => new()
    {
        SiteKey = siteKey,
        Mode = mode,
        Status = CrawlStatus.Running,
        MaxPages = maxPages,
        MaxDepth = maxDepth,
        CreatedByUserId = userId,
        StartedAt = now
    };

    public void MarkLimitReached() => LimitReached = true;

    public void Complete(DateTimeOffset now)
    {
        Status = CrawlStatus.Completed;
        FinishedAt = now;
    }

    /// <summary>A dead-lettered job was retried after the crawl had finished: the crawl is live again.</summary>
    public void Reopen()
    {
        Status = CrawlStatus.Running;
        FinishedAt = null;
    }

    public void Cancel(DateTimeOffset now)
    {
        Status = CrawlStatus.Cancelled;
        FinishedAt = now;
    }
}

/// <summary>
/// The crawl's work item for one URL: the durable record behind a queue message. Keyed by (crawl, URL hash), so
/// publishing or processing the same URL twice always lands on the same row.
/// </summary>
public sealed class CrawlUrl
{
    private CrawlUrl() { }

    public Guid CrawlId { get; private set; }
    public string UrlHash { get; private set; } = string.Empty;
    public string Url { get; private set; } = string.Empty;
    public int Depth { get; private set; }
    public CrawlUrlStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public PageOutcome Outcome { get; private set; }
    public int? HttpStatus { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsTerminal => Status is CrawlUrlStatus.Succeeded or CrawlUrlStatus.Failed or CrawlUrlStatus.Dead or CrawlUrlStatus.Skipped;

    public static CrawlUrl Create(Guid crawlId, string urlHash, string url, int depth, DateTimeOffset now) => new()
    {
        CrawlId = crawlId,
        UrlHash = urlHash,
        Url = url,
        Depth = depth,
        Status = CrawlUrlStatus.Queued,
        CreatedAt = now,
        UpdatedAt = now
    };

    /// <summary>Assigned (not incremented) from the message's attempt number, so a redelivery stays idempotent.</summary>
    public void Start(int attemptNumber, DateTimeOffset now)
    {
        Status = CrawlUrlStatus.Processing;
        Attempts = attemptNumber;
        UpdatedAt = now;
    }

    public void Succeed(PageOutcome outcome, int? httpStatus, DateTimeOffset now)
    {
        Status = outcome is PageOutcome.BlockedByRobots or PageOutcome.NotHtml ? CrawlUrlStatus.Skipped : CrawlUrlStatus.Succeeded;
        Outcome = outcome;
        HttpStatus = httpStatus;
        LastError = null;
        UpdatedAt = now;
    }

    public void ScheduleRetry(string error, int? httpStatus, DateTimeOffset now)
    {
        Status = CrawlUrlStatus.Retrying;
        LastError = error;
        HttpStatus = httpStatus;
        UpdatedAt = now;
    }

    public void Defer(DateTimeOffset now)
    {
        Status = CrawlUrlStatus.Retrying;
        UpdatedAt = now;
    }

    public void Fail(string error, int? httpStatus, PageOutcome outcome, DateTimeOffset now)
    {
        Status = CrawlUrlStatus.Failed;
        Outcome = outcome;
        LastError = error;
        HttpStatus = httpStatus;
        UpdatedAt = now;
    }

    public void Kill(string error, int? httpStatus, DateTimeOffset now)
    {
        Status = CrawlUrlStatus.Dead;
        LastError = error;
        HttpStatus = httpStatus;
        UpdatedAt = now;
    }

    public void Requeue(DateTimeOffset now)
    {
        Status = CrawlUrlStatus.Queued;
        Attempts = 0;
        LastError = null;
        UpdatedAt = now;
    }
}
