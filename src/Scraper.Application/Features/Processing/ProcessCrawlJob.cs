using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Crawling;
using Scraper.Application.Sites;
using Scraper.Domain.Common;
using Scraper.Domain.Documents;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Processing;

/// <summary>Process one URL of a crawl: robots, rate limit, fetch, clean, validate, version, store, discover links.</summary>
/// <param name="Redelivered">The broker flagged the message as redelivered (a worker died or lost its connection).</param>
public sealed record ProcessCrawlJobCommand(CrawlJob Job, bool Redelivered) : ICommand<JobDisposition>;

/// <summary>Called by the worker when processing threw: applies the same retry / dead-letter policy.</summary>
public sealed record ReportJobCrashCommand(CrawlJob Job, string Error) : ICommand<JobDisposition>;

public sealed class ReportJobCrashHandler(JobFailurePolicy failures) : ICommandHandler<ReportJobCrashCommand, JobDisposition>
{
    public async Task<Result<JobDisposition>> Handle(ReportJobCrashCommand request, CancellationToken ct) =>
        Result.Success(await failures.HandleTransientFailureAsync(request.Job, request.Error, null, null, ct));
}

/// <remarks>
/// Idempotent by construction: the page is keyed by its normalized URL, a version is only added when the content hash
/// differs from the current one (guarded by unique keys), the raw row is keyed by (crawl, URL), and the work item is
/// keyed by (crawl, URL hash). Running the same job twice, or on two workers at once, gives the result of running it once.
/// Order matters: child jobs are enqueued before the work item is marked Succeeded, so a terminal row means the
/// children exist.
/// </remarks>
public sealed class ProcessCrawlJobHandler(
    ISiteCatalog sites,
    ICrawlRepository crawls,
    ICrawlUrlRepository crawlUrls,
    IPageRepository pages,
    IRawPageRepository rawPages,
    IRobotsService robots,
    IDomainRateLimiter rateLimiter,
    IPageFetcherResolver fetchers,
    IDocumentParser parser,
    IDocumentSchemaValidator schemaValidator,
    CrawlFrontier frontier,
    JobFailurePolicy failures,
    IUnitOfWork uow,
    IAiJobQueue aiQueue,
    AiIndexingPolicy aiPolicy,
    IOptions<CrawlerOptions> options,
    TimeProvider clock,
    ILogger<ProcessCrawlJobHandler> logger) : ICommandHandler<ProcessCrawlJobCommand, JobDisposition>
{
    private const int MaxPersistAttempts = 3;
    private static readonly JobDisposition Done = new JobDisposition.Completed();

    public async Task<Result<JobDisposition>> Handle(ProcessCrawlJobCommand command, CancellationToken ct) =>
        Result.Success(await ProcessAsync(command, ct));

    private async Task<JobDisposition> ProcessAsync(ProcessCrawlJobCommand command, CancellationToken ct)
    {
        var job = command.Job;
        var opts = options.Value;

        var site = sites.Find(job.SiteKey);
        var crawl = await crawls.GetAsync(job.CrawlId, ct);
        if (site is null || crawl is null || crawl.Status == CrawlStatus.Cancelled)
        {
            logger.LogWarning("Dropping job for {Url}: site or crawl is unknown or cancelled", job.Url);
            return Done;
        }

        var crawlUrl = await crawlUrls.GetAsync(job.CrawlId, job.UrlHash, ct);
        if (crawlUrl is null)
        {
            await crawlUrls.AddIfAbsentAsync(CrawlUrl.Create(job.CrawlId, job.UrlHash, job.Url, job.Depth, clock.GetUtcNow()), ct);
            crawlUrl = await crawlUrls.GetAsync(job.CrawlId, job.UrlHash, ct);
        }

        if (crawlUrl is null || crawlUrl.IsTerminal)
        {
            logger.LogDebug("Duplicate delivery for already finished {Url}; acknowledging", job.Url);
            return Done;
        }

        crawlUrl.Start(job.Attempt + 1, clock.GetUtcNow());
        await uow.SaveChangesAsync(ct);

        var uri = new Uri(job.Url);
        var reprocess = command.Redelivered || job.Attempt > 0;

        // 1. robots.txt
        var robotsResult = await robots.CheckAsync(uri, ct);
        if (robotsResult.IsFailure)
        {
            return await failures.HandleTransientFailureAsync(job, robotsResult.Error.Message, null, null, ct);
        }

        if (!robotsResult.Value.Allowed)
        {
            logger.LogInformation("robots.txt disallows {Url}; skipped", job.Url);
            crawlUrl.Succeed(PageOutcome.BlockedByRobots, null, clock.GetUtcNow());
            await uow.SaveChangesAsync(ct);
            return Done;
        }

        // 2. politeness: one token bucket per host, shared by every worker
        var rps = site.RequestsPerSecond;
        if (robotsResult.Value.CrawlDelaySeconds is > 0 and var crawlDelay)
        {
            rps = Math.Min(rps, 1 / crawlDelay);
        }

        var deferral = await WaitForTurnAsync(uri.Host, rps, opts, ct);
        if (deferral is { } defer)
        {
            crawlUrl.Defer(clock.GetUtcNow());
            await uow.SaveChangesAsync(ct);
            return new JobDisposition.Defer(defer);
        }

        // 3. fetch (conditional when we already hold the page)
        var existing = await pages.GetByUrlHashAsync(site.Key, job.UrlHash, ct);
        var conditional = existing is { Status: PageStatus.Active, CurrentVersionId: not null };
        var fetch = await fetchers.For(site.FetchMode).FetchAsync(
            new FetchRequest(uri, site, conditional ? existing!.ETag : null, conditional ? existing!.LastModifiedHeader : null), ct);

        if (fetch.IsThrottled)
        {
            // Everyone must back off, not only this worker.
            await rateLimiter.PenalizeAsync(
                uri.Host, fetch.RetryAfter ?? opts.Backoff.Compute(job.Attempt + 1, null), ct);
        }

        if (fetch.IsTransient)
        {
            var error = fetch.ErrorMessage ?? $"HTTP {fetch.StatusCode}";
            return await failures.HandleTransientFailureAsync(job, error, fetch.StatusCode == 0 ? null : fetch.StatusCode, fetch.RetryAfter, ct);
        }

        var now = clock.GetUtcNow();

        if (fetch.IsGone)
        {
            existing?.MarkRemoved(now);
            crawlUrl.Succeed(PageOutcome.Removed, fetch.StatusCode, now);
            await uow.SaveChangesAsync(ct);
            logger.LogInformation("{Url} is gone ({Status}); marked removed", job.Url, fetch.StatusCode);
            return Done;
        }

        if (fetch.IsNotModified && existing is not null)
        {
            existing.MarkSeen(job.CrawlId, now, fetch.ETag, fetch.LastModified);
            await uow.SaveChangesAsync(ct);
            var storedLinks = await pages.GetCurrentLinkTargetsAsync(existing.Id, ct);
            await frontier.EnqueueAsync(crawl, site, storedLinks, job.Depth, reprocess, ct);
            return await FinishAsync(job, PageOutcome.NotModified, fetch.StatusCode, ct);
        }

        if (!fetch.IsSuccess || fetch.Html is null)
        {
            return await RejectAsync(job, $"HTTP {fetch.StatusCode}: not retryable", fetch.StatusCode, ct);
        }

        if (fetch.ContentType is { } type && !type.Contains("html", StringComparison.OrdinalIgnoreCase))
        {
            return await FinishAsync(job, PageOutcome.NotHtml, fetch.StatusCode, ct);
        }

        // 4. clean + validate
        ParsedDocument document;
        try
        {
            var parsed = parser.Parse(fetch.Html, new Uri(fetch.FinalUrl ?? job.Url), site);
            document = parsed with { Url = job.Url, Links = parsed.Links.Take(opts.MaxLinksPerPage).ToList() };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not parse {Url}", job.Url);
            return await RejectAsync(job, $"parse error: {ex.Message}", fetch.StatusCode, ct);
        }

        var violations = schemaValidator.Validate(document, site);
        if (violations.Count > 0)
        {
            var reason = string.Join("; ", violations);
            logger.LogWarning("Document rejected: {Url}: {Reason}", job.Url, reason);
            await frontier.EnqueueAsync(crawl, site, document.Links.Select(l => l.TargetUrl), job.Depth, reprocess, ct);
            return await RejectAsync(job, $"schema validation failed: {reason}", fetch.StatusCode, ct);
        }

        // 5. version + store (idempotent, conflict-safe)
        var outcome = await PersistAsync(job, site, document, fetch, ct);

        // 6. discover links, then mark the work item finished
        await frontier.EnqueueAsync(crawl, site, document.Links.Select(l => l.TargetUrl), job.Depth, reprocess, ct);
        return await FinishAsync(job, outcome, fetch.StatusCode, ct);
    }

    private async Task<TimeSpan?> WaitForTurnAsync(string host, double rps, CrawlerOptions opts, CancellationToken ct)
    {
        var waited = TimeSpan.Zero;
        var maxInline = TimeSpan.FromSeconds(opts.MaxInlineRateLimitWaitSeconds);
        while (true)
        {
            var wait = await rateLimiter.TryAcquireAsync(host, rps, ct);
            if (wait <= TimeSpan.Zero)
            {
                return null;
            }

            if (waited + wait > maxInline)
            {
                return wait;
            }

            // A little jitter so workers woken at the same instant do not all grab for the same token.
            var pause = wait + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 25));
            await Task.Delay(pause, clock, ct);
            waited += pause;
        }
    }

    private async Task<PageOutcome> PersistAsync(CrawlJob job, SiteDefinition site, ParsedDocument document, FetchResult fetch, CancellationToken ct)
    {
        var hash = ContentHasher.Compute(document.Title, document.Blocks, document.Fields);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var now = clock.GetUtcNow();
                var page = await pages.GetByUrlHashAsync(site.Key, job.UrlHash, ct);
                if (page is null)
                {
                    page = Page.Create(site.Key, job.Url, job.UrlHash, now);
                    await pages.AddAsync(page, ct);
                }

                var (outcome, version) = page.ApplyDocument(document, hash, job.CrawlId, now, fetch.ETag, fetch.LastModified);
                if (version is not null)
                {
                    await pages.AddVersionAsync(version, ct);
                }

                var raw = RawPage.Create(
                    job.CrawlId, site.Key, job.Url, job.UrlHash, fetch.StatusCode, fetch.ContentType,
                    fetch.ETag, fetch.LastModified, fetch.Html!, now, fetch.DurationMs);
                raw.LinkToPage(page.Id);
                await rawPages.UpsertAsync(raw, ct);

                await uow.SaveChangesAsync(ct);

                if (version is not null && aiPolicy.ShouldIndex(site, job.Url))
                {
                    await QueueIndexingAsync(version.Id, job.Url, ct);
                }

                return outcome;
            }
            catch (DataConflictException) when (attempt < MaxPersistAttempts)
            {
                // Another worker stored the same page/version first. Start over: we will now see its state.
                uow.DiscardChanges();
                logger.LogDebug("Concurrent write for {Url}; re-evaluating (attempt {Attempt})", job.Url, attempt);
            }
        }
    }

    /// <summary>
    /// Hands a new page version to the AI workers. A failure here must not fail the crawl job (the page is already stored);
    /// the reconciler finds versions without chunks and queues them again.
    /// </summary>
    private async Task QueueIndexingAsync(Guid pageVersionId, string url, CancellationToken ct)
    {
        try
        {
            await aiQueue.PublishAsync(AiJob.Create(AiJobType.ChunkPage, pageVersionId), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Could not queue indexing for {Url}; the reconciler will retry: {Message}", url, ex.Message);
        }
    }

    private async Task<JobDisposition> FinishAsync(CrawlJob job, PageOutcome outcome, int status, CancellationToken ct)
    {
        var row = await crawlUrls.GetAsync(job.CrawlId, job.UrlHash, ct);
        row?.Succeed(outcome, status, clock.GetUtcNow());
        await uow.SaveChangesAsync(ct);
        return Done;
    }

    private async Task<JobDisposition> RejectAsync(CrawlJob job, string reason, int status, CancellationToken ct)
    {
        var row = await crawlUrls.GetAsync(job.CrawlId, job.UrlHash, ct);
        row?.Fail(reason, status == 0 ? null : status, PageOutcome.Rejected, clock.GetUtcNow());
        await uow.SaveChangesAsync(ct);
        return Done;
    }
}
