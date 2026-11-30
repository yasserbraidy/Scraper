using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Domain.Common;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Crawls;

public sealed record MaintenanceReport(int Completed, int PagesMarkedRemoved, int Republished);

/// <summary>
/// Housekeeping run by the workers on a timer (guarded by a distributed lock, and idempotent anyway):
/// 1. a crawl with no unfinished URLs is completed, and pages it did not see are marked removed;
/// 2. when the queues are empty but URLs are still "queued" (a message was lost, e.g. a crash between the database
///    write and the publish), those URLs are published again.
/// </summary>
public sealed record MaintainCrawlsCommand : ICommand<MaintenanceReport>;

public sealed class MaintainCrawlsHandler(
    ICrawlRepository crawls,
    ICrawlUrlRepository crawlUrls,
    IPageRepository pages,
    IJobQueue queue,
    IOptions<CrawlerOptions> options,
    TimeProvider clock,
    ILogger<MaintainCrawlsHandler> logger) : ICommandHandler<MaintainCrawlsCommand, MaintenanceReport>
{
    public async Task<Result<MaintenanceReport>> Handle(MaintainCrawlsCommand request, CancellationToken ct)
    {
        var opts = options.Value;
        var now = clock.GetUtcNow();
        int completed = 0, removed = 0, republished = 0;

        QueueStats? stats = null;

        foreach (var crawl in await crawls.ListRunningAsync(ct))
        {
            if (now - crawl.StartedAt < TimeSpan.FromSeconds(opts.FinalizeGraceSeconds))
            {
                continue;
            }

            if (await crawlUrls.CountNonTerminalAsync(crawl.Id, ct) == 0)
            {
                if (!await crawls.TryCompleteAsync(crawl.Id, now, ct))
                {
                    continue; // another worker completed it
                }

                completed++;
                var fresh = await crawls.GetAsync(crawl.Id, ct);
                if (fresh is { LimitReached: false })
                {
                    var n = await pages.MarkUnseenAsRemovedAsync(crawl.SiteKey, crawl.Id, now, ct);
                    removed += n;
                    logger.LogInformation("Crawl {CrawlId} ({Site}) completed; {Removed} page(s) no longer present were marked removed", crawl.Id, crawl.SiteKey, n);
                }
                else
                {
                    logger.LogInformation("Crawl {CrawlId} ({Site}) completed at its page limit; removal detection skipped", crawl.Id, crawl.SiteKey);
                }

                continue;
            }

            stats ??= await queue.GetStatsAsync(ct);
            if (stats.Ready + stats.Retrying > 0)
            {
                continue;
            }

            var stale = await crawlUrls.ListStaleQueuedAsync(crawl.Id, now - TimeSpan.FromSeconds(opts.StaleQueuedSeconds), 200, ct);
            foreach (var row in stale)
            {
                await queue.PublishAsync(new CrawlJob(row.CrawlId, crawl.SiteKey, row.Url, row.UrlHash, row.Depth, Math.Max(0, row.Attempts)), ct);
                republished++;
            }

            if (stale.Count > 0)
            {
                logger.LogWarning("Crawl {CrawlId}: queues are empty but {Count} URL(s) were still queued; re-published", crawl.Id, stale.Count);
            }
        }

        return new MaintenanceReport(completed, removed, republished);
    }
}
