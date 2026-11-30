using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Domain.Entities;

namespace Scraper.Application.Features.Processing;

/// <summary>What the worker must do with the queue message once the job handler returns.</summary>
public abstract record JobDisposition
{
    /// <summary>Done (or deliberately dropped). Acknowledge the message.</summary>
    public sealed record Completed : JobDisposition;

    /// <summary>Failed transiently. Re-publish with attempt+1 after <paramref name="Delay"/>.</summary>
    public sealed record Retry(TimeSpan Delay, string Error) : JobDisposition;

    /// <summary>Not attempted yet (rate limit). Re-publish unchanged after <paramref name="Delay"/>; no attempt is used.</summary>
    public sealed record Defer(TimeSpan Delay) : JobDisposition;

    /// <summary>Retries exhausted. Already recorded in the dead-letter table; mirror it to the dead-letter queue.</summary>
    public sealed record Dead(string Error) : JobDisposition;
}

/// <summary>
/// One place that decides between "retry with backoff" and "dead-letter" and records the decision, so the job
/// handler and the worker's crash path behave identically.
/// </summary>
public sealed class JobFailurePolicy(
    ICrawlUrlRepository crawlUrls,
    IDeadLetterRepository deadLetters,
    IUnitOfWork uow,
    IOptions<CrawlerOptions> options,
    TimeProvider clock,
    ILogger<JobFailurePolicy> logger)
{
    public async Task<JobDisposition> HandleTransientFailureAsync(
        CrawlJob job, string error, int? httpStatus, TimeSpan? retryAfter, CancellationToken ct)
    {
        var opts = options.Value;
        var attemptsUsed = job.Attempt + 1;
        var now = clock.GetUtcNow();
        var crawlUrl = await crawlUrls.GetAsync(job.CrawlId, job.UrlHash, ct);

        if (attemptsUsed >= opts.MaxAttempts)
        {
            var dead = await deadLetters.GetByJobAsync(job.CrawlId, job.UrlHash, ct);
            if (dead is null)
            {
                await deadLetters.AddAsync(
                    DeadLetterJob.Create(job.CrawlId, job.SiteKey, job.Url, job.UrlHash, job.Depth, attemptsUsed, error, now), ct);
            }
            else
            {
                dead.Record(attemptsUsed, error, now);
            }

            crawlUrl?.Kill(error, httpStatus, now);
            await uow.SaveChangesAsync(ct);
            logger.LogWarning("Job dead-lettered after {Attempts} attempts: {Url} ({Error})", attemptsUsed, job.Url, error);
            return new JobDisposition.Dead(error);
        }

        var delay = opts.Backoff.Compute(attemptsUsed, retryAfter);
        crawlUrl?.ScheduleRetry(error, httpStatus, now);
        await uow.SaveChangesAsync(ct);
        logger.LogInformation(
            "Attempt {Attempt}/{Max} failed for {Url}: {Error}. Retrying in {Delay:0.0}s",
            attemptsUsed, opts.MaxAttempts, job.Url, error, delay.TotalSeconds);
        return new JobDisposition.Retry(delay, error);
    }
}
