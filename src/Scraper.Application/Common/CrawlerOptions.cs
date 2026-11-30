using Scraper.Domain.Crawling;

namespace Scraper.Application.Common;

/// <summary>Crawler behaviour shared by the worker and the API. Bound from configuration section "Crawler".</summary>
public sealed class CrawlerOptions
{
    public const string SectionName = "Crawler";

    /// <summary>Descriptive User-Agent with a contact address, as required by the assignment's compliance rules.</summary>
    public string UserAgent { get; set; } = "ScraperBot/1.0 (+https://example.org/bot; mailto:crawler@example.org)";

    /// <summary>Total attempts (first try included) before a job goes to the dead-letter queue.</summary>
    public int MaxAttempts { get; set; } = 5;

    public int RequestTimeoutSeconds { get; set; } = 15;
    public double BackoffBaseSeconds { get; set; } = 2;
    public double BackoffMaxSeconds { get; set; } = 300;
    public double MaxRetryAfterSeconds { get; set; } = 600;

    /// <summary>A worker waits this long at most for a rate-limit token before handing the job back with a delay.</summary>
    public double MaxInlineRateLimitWaitSeconds { get; set; } = 10;

    public int MaxLinksPerPage { get; set; } = 500;

    /// <summary>Queued URLs older than this, with an empty queue, are re-published by the reconciler.</summary>
    public int StaleQueuedSeconds { get; set; } = 90;

    /// <summary>A crawl is not considered finished before this grace period has passed since it started.</summary>
    public int FinalizeGraceSeconds { get; set; } = 10;

    /// <summary>The product token of <see cref="UserAgent"/> ("ScraperBot"), used to pick the robots.txt group.</summary>
    public string UserAgentToken
    {
        get
        {
            var first = UserAgent.Split(' ', '/')[0];
            return string.IsNullOrWhiteSpace(first) ? "ScraperBot" : first;
        }
    }

    public BackoffPolicy Backoff => new(
        TimeSpan.FromSeconds(BackoffBaseSeconds),
        TimeSpan.FromSeconds(BackoffMaxSeconds),
        TimeSpan.FromSeconds(MaxRetryAfterSeconds));
}
