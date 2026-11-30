using Microsoft.Extensions.Logging;
using Scraper.Application.Abstractions;
using Scraper.Application.Sites;
using Scraper.Domain.Crawling;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Application.Crawling;

/// <summary>
/// Decides which discovered URLs become jobs. A URL is admitted once per crawl across all workers (shared seen set),
/// within the site's scope, depth and page budget. For each admitted URL the durable crawl_urls row is written
/// before the message is published, so a lost message can always be re-published from the row.
/// </summary>
public sealed class CrawlFrontier(
    ISeenUrlStore seen,
    ICrawlUrlRepository crawlUrls,
    ICrawlRepository crawls,
    IJobQueue queue,
    TimeProvider clock,
    ILogger<CrawlFrontier> logger)
{
    /// <param name="reprocess">
    /// True when the parent job is being run again (redelivery or retry). The seen set may then already contain URLs
    /// whose message was never published (a crash in between), so unfinished rows are published again. Duplicates are
    /// harmless: a job whose row is already terminal is dropped.
    /// </param>
    /// <returns>How many jobs were published.</returns>
    public async Task<int> EnqueueAsync(
        Crawl crawl,
        SiteDefinition site,
        IEnumerable<string> candidateUrls,
        int parentDepth,
        bool reprocess,
        CancellationToken ct)
    {
        var depth = parentDepth + 1;
        if (depth > crawl.MaxDepth)
        {
            return 0;
        }

        var published = 0;
        var limitFlagged = false;

        foreach (var url in candidateUrls.Distinct(StringComparer.Ordinal))
        {
            if (!site.IsUrlAllowed(url) || LooksLikeBinaryResource(url))
            {
                continue;
            }

            var hash = Domain.Documents.ContentHasher.HashUrl(url);
            var admit = await seen.TryAdmitAsync(crawl.Id, hash, crawl.MaxPages, ct);

            switch (admit)
            {
                case AdmitResult.LimitReached:
                    if (!limitFlagged)
                    {
                        await crawls.MarkLimitReachedAsync(crawl.Id, ct);
                        limitFlagged = true;
                    }

                    break;

                case AdmitResult.Admitted:
                    await crawlUrls.AddIfAbsentAsync(CrawlUrl.Create(crawl.Id, hash, url, depth, clock.GetUtcNow()), ct);
                    await queue.PublishAsync(new CrawlJob(crawl.Id, site.Key, url, hash, depth, 0), ct);
                    published++;
                    break;

                case AdmitResult.AlreadySeen when reprocess:
                    var existing = await crawlUrls.GetAsync(crawl.Id, hash, ct);
                    if (existing is null)
                    {
                        await crawlUrls.AddIfAbsentAsync(CrawlUrl.Create(crawl.Id, hash, url, depth, clock.GetUtcNow()), ct);
                        existing = await crawlUrls.GetAsync(crawl.Id, hash, ct);
                    }

                    if (existing is { Status: CrawlUrlStatus.Queued })
                    {
                        await queue.PublishAsync(new CrawlJob(crawl.Id, site.Key, url, hash, depth, 0), ct);
                        published++;
                    }

                    break;
            }
        }

        if (published > 0)
        {
            logger.LogDebug("Crawl {CrawlId}: {Count} URL(s) queued at depth {Depth}", crawl.Id, published, depth);
        }

        return published;
    }

    private static readonly HashSet<string> BinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".webp", ".svg", ".ico", ".css", ".js", ".json", ".xml", ".zip", ".gz", ".tar",
        ".pdf", ".mp3", ".mp4", ".avi", ".mov", ".woff", ".woff2", ".ttf", ".eot", ".exe", ".dmg"
    };

    /// <summary>Cheap pre-filter: do not spend a request (and a rate-limit token) on obvious non-pages.</summary>
    internal static bool LooksLikeBinaryResource(string url)
    {
        var path = new Uri(url).AbsolutePath;
        var dot = path.LastIndexOf('.');
        return dot > path.LastIndexOf('/') && BinaryExtensions.Contains(path[dot..]);
    }

    /// <summary>Seeds a crawl with the site's start URLs (depth 0).</summary>
    public async Task<int> SeedAsync(Crawl crawl, SiteDefinition site, CancellationToken ct)
    {
        var seeds = site.StartUrls
            .Select(u => UrlNormalizer.TryNormalize(u, null, out var n) ? n : null)
            .Where(n => n is not null)
            .Select(n => n!)
            .ToList();

        // Seeds are depth 0, so enqueue them as children of a virtual depth -1 parent.
        return await EnqueueAsync(crawl, site, seeds, -1, reprocess: false, ct);
    }
}
