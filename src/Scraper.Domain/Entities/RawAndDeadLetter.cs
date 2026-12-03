using Scraper.Domain.Common;
using Scraper.Domain.Enums;

namespace Scraper.Domain.Entities;

/// <summary>The unprocessed result of one fetch: HTML, status code and fetch time. One row per (crawl, URL).</summary>
public sealed class RawPage : Entity
{
    private RawPage() { }

    public Guid CrawlId { get; private set; }
    public string SiteKey { get; private set; } = string.Empty;
    public string Url { get; private set; } = string.Empty;
    public string UrlHash { get; private set; } = string.Empty;
    public Guid? PageId { get; private set; }
    public int StatusCode { get; private set; }
    public string? ContentType { get; private set; }
    public string? ETag { get; private set; }
    public string? LastModifiedHeader { get; private set; }
    public string Html { get; private set; } = string.Empty;
    public DateTimeOffset FetchedAt { get; private set; }
    public int FetchDurationMs { get; private set; }

    public static RawPage Create(
        Guid crawlId, string siteKey, string url, string urlHash, int statusCode, string? contentType,
        string? etag, string? lastModified, string html, DateTimeOffset fetchedAt, int durationMs) => new()
        {
            CrawlId = crawlId,
            SiteKey = siteKey,
            Url = url,
            UrlHash = urlHash,
            StatusCode = statusCode,
            ContentType = contentType,
            ETag = etag,
            LastModifiedHeader = lastModified,
            Html = html,
            FetchedAt = fetchedAt,
            FetchDurationMs = durationMs
        };

    /// <summary>Re-fetching the same URL in the same crawl (a retry) overwrites the earlier attempt.</summary>
    public void Overwrite(RawPage other)
    {
        StatusCode = other.StatusCode;
        ContentType = other.ContentType;
        ETag = other.ETag;
        LastModifiedHeader = other.LastModifiedHeader;
        Html = other.Html;
        FetchedAt = other.FetchedAt;
        FetchDurationMs = other.FetchDurationMs;
    }

    public void LinkToPage(Guid pageId) => PageId = pageId;
}

/// <summary>A job that exhausted its retries: URL, last error and attempt count. Admins can retry it.</summary>
public sealed class DeadLetterJob : Entity
{
    private DeadLetterJob() { }

    public Guid CrawlId { get; private set; }
    public string SiteKey { get; private set; } = string.Empty;
    public string Url { get; private set; } = string.Empty;
    public string UrlHash { get; private set; } = string.Empty;
    public int Depth { get; private set; }
    public int Attempts { get; private set; }
    public string LastError { get; private set; } = string.Empty;
    public DeadLetterStatus Status { get; private set; }
    public DateTimeOffset FailedAt { get; private set; }
    public DateTimeOffset? RetriedAt { get; private set; }

    public static DeadLetterJob Create(Guid crawlId, string siteKey, string url, string urlHash, int depth, int attempts, string error, DateTimeOffset now) => new()
    {
        CrawlId = crawlId,
        SiteKey = siteKey,
        Url = url,
        UrlHash = urlHash,
        Depth = depth,
        Attempts = attempts,
        LastError = error,
        Status = DeadLetterStatus.Dead,
        FailedAt = now
    };

    /// <summary>Idempotent: processing the same dying job twice updates the one row.</summary>
    public void Record(int attempts, string error, DateTimeOffset now)
    {
        Attempts = attempts;
        LastError = error;
        Status = DeadLetterStatus.Dead;
        FailedAt = now;
        RetriedAt = null;
    }

    public void MarkRetried(DateTimeOffset now)
    {
        Status = DeadLetterStatus.Retried;
        RetriedAt = now;
    }
}
