using Microsoft.EntityFrameworkCore;
using Scraper.Application.Abstractions;
using Scraper.Application.Features.Tracking;
using Scraper.Domain.Enums;

namespace Scraper.Infrastructure.Persistence;

/// <summary>Monitoring read side: everything is derived from the durable tables, so it needs no extra write path.</summary>
public sealed class TrackingReadRepository(AppDbContext db) : ITrackingReadRepository
{
    public async Task<ThroughputDto> GetThroughputAsync(int windowMinutes, int bucketSeconds, DateTimeOffset now, CancellationToken ct)
    {
        var since = now.AddMinutes(-windowMinutes);
        var rows = await db.CrawlUrls.AsNoTracking()
            .Where(u => u.UpdatedAt >= since && u.Status != CrawlUrlStatus.Queued && u.Status != CrawlUrlStatus.Processing)
            .Select(u => new { u.UpdatedAt, u.Status })
            .ToListAsync(ct);

        var bucketTicks = TimeSpan.FromSeconds(bucketSeconds).Ticks;
        var startTicks = since.UtcTicks / bucketTicks * bucketTicks;
        var count = (int)((now.UtcTicks - startTicks) / bucketTicks) + 1;
        var grouped = rows.GroupBy(r => (r.UpdatedAt.UtcTicks - startTicks) / bucketTicks).ToDictionary(g => g.Key, g => g.ToList());

        var points = Enumerable.Range(0, count).Select(i =>
        {
            var items = grouped.GetValueOrDefault(i) ?? [];
            return new ThroughputPointDto(
                new DateTimeOffset(startTicks + i * bucketTicks, TimeSpan.Zero),
                items.Count(x => x.Status == CrawlUrlStatus.Succeeded),
                items.Count(x => x.Status is CrawlUrlStatus.Failed or CrawlUrlStatus.Dead),
                items.Count(x => x.Status == CrawlUrlStatus.Retrying),
                items.Count(x => x.Status == CrawlUrlStatus.Skipped));
        }).ToList();

        var finished = rows.Count(r => r.Status is CrawlUrlStatus.Succeeded or CrawlUrlStatus.Failed or CrawlUrlStatus.Dead or CrawlUrlStatus.Skipped);
        var recent = rows.Count(r => r.Status == CrawlUrlStatus.Succeeded && r.UpdatedAt >= now.AddMinutes(-1));
        return new ThroughputDto(windowMinutes, bucketSeconds, finished, recent, points);
    }

    public async Task<PagedResult<JobDto>> ListJobsAsync(
        Guid? crawlId, string? site, CrawlUrlStatus? status, string? urlContains, int page, int pageSize, CancellationToken ct)
    {
        var query = from u in db.CrawlUrls.AsNoTracking()
                    join c in db.Crawls.AsNoTracking() on u.CrawlId equals c.Id
                    select new { u, c.SiteKey };

        if (crawlId is { } id)
        {
            query = query.Where(x => x.u.CrawlId == id);
        }

        if (!string.IsNullOrWhiteSpace(site))
        {
            query = query.Where(x => x.SiteKey == site);
        }

        if (status is { } s)
        {
            query = query.Where(x => x.u.Status == s);
        }

        if (!string.IsNullOrWhiteSpace(urlContains))
        {
            var term = "%" + urlContains.Trim().Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(x => EF.Functions.ILike(x.u.Url, term));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.u.UpdatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new JobDto(
                x.u.CrawlId, x.SiteKey, x.u.Url, x.u.Depth, x.u.Status, x.u.Outcome, x.u.Attempts, x.u.HttpStatus, x.u.LastError,
                x.u.CreatedAt, x.u.UpdatedAt,
                db.Pages.Where(p => p.SiteKey == x.SiteKey && p.UrlHash == x.u.UrlHash).Select(p => (Guid?)p.Id).FirstOrDefault()))
            .ToListAsync(ct);

        return new PagedResult<JobDto>(items, page, pageSize, total);
    }

    public async Task<IReadOnlyList<ActivityEventDto>> GetActivityAsync(int take, IReadOnlyCollection<string>? types, CancellationToken ct)
    {
        bool Wants(string prefix) => types is null || types.Count == 0 || types.Any(t => t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        var events = new List<ActivityEventDto>();

        if (Wants("crawl"))
        {
            var crawls = await db.Crawls.AsNoTracking().OrderByDescending(c => c.StartedAt).Take(take).ToListAsync(ct);
            foreach (var c in crawls)
            {
                events.Add(new ActivityEventDto("crawl.started", "info", c.StartedAt, $"{c.Mode} crawl started", $"Site {c.SiteKey}", c.SiteKey, null, c.Id, null));
                if (c.FinishedAt is { } finished)
                {
                    events.Add(new ActivityEventDto(
                        "crawl.finished", c.Status == CrawlStatus.Completed ? "ok" : "warn", finished,
                        $"Crawl {c.Status.ToString().ToLowerInvariant()}", c.LimitReached ? "Page limit reached" : $"Site {c.SiteKey}",
                        c.SiteKey, null, c.Id, null));
                }
            }
        }

        if (Wants("job"))
        {
            var jobs = await (from u in db.CrawlUrls.AsNoTracking()
                              where u.Status == CrawlUrlStatus.Retrying || u.Status == CrawlUrlStatus.Dead || u.Status == CrawlUrlStatus.Failed
                              orderby u.UpdatedAt descending
                              join c in db.Crawls.AsNoTracking() on u.CrawlId equals c.Id
                              select new { u, c.SiteKey }).Take(take).ToListAsync(ct);
            foreach (var j in jobs)
            {
                var (type, severity, title) = j.u.Status switch
                {
                    CrawlUrlStatus.Dead => ("job.dead", "bad", "Job dead-lettered"),
                    CrawlUrlStatus.Failed => ("job.failed", "bad", "Job failed"),
                    _ => ("job.retry", "warn", $"Job retrying (attempt {j.u.Attempts})")
                };
                events.Add(new ActivityEventDto(type, severity, j.u.UpdatedAt, title, j.u.LastError, j.SiteKey, j.u.Url, j.u.CrawlId, null));
            }

            var retried = await db.DeadLetterJobs.AsNoTracking()
                .Where(d => d.RetriedAt != null).OrderByDescending(d => d.RetriedAt).Take(take).ToListAsync(ct);
            events.AddRange(retried.Select(d => new ActivityEventDto(
                "job.requeued", "info", d.RetriedAt!.Value, "Dead-letter job re-queued by an admin", d.LastError, d.SiteKey, d.Url, d.CrawlId, null)));
        }

        if (Wants("page"))
        {
            var versions = await (from v in db.PageVersions.AsNoTracking()
                                  orderby v.CrawledAt descending
                                  join p in db.Pages.AsNoTracking() on v.PageId equals p.Id
                                  select new { v.VersionNo, v.Title, v.CrawledAt, v.CrawlId, p.Id, p.SiteKey, p.Url }).Take(take).ToListAsync(ct);
            events.AddRange(versions.Select(v => v.VersionNo == 1
                ? new ActivityEventDto("page.new", "info", v.CrawledAt, "New page discovered", v.Title, v.SiteKey, v.Url, v.CrawlId, v.Id)
                : new ActivityEventDto("page.changed", "ok", v.CrawledAt, $"Page changed (v{v.VersionNo})", v.Title, v.SiteKey, v.Url, v.CrawlId, v.Id)));

            var removed = await db.Pages.AsNoTracking()
                .Where(p => p.RemovedAt != null).OrderByDescending(p => p.RemovedAt).Take(take).ToListAsync(ct);
            events.AddRange(removed.Select(p => new ActivityEventDto(
                "page.removed", "warn", p.RemovedAt!.Value, "Page disappeared and was marked removed", p.Title, p.SiteKey, p.Url, p.LastCrawlId, p.Id)));
        }

        return events
            .Where(e => types is null || types.Count == 0 || types.Contains(e.Type, StringComparer.OrdinalIgnoreCase) || types.Any(t => e.Type.StartsWith(t + ".", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(e => e.Time).Take(take).ToList();
    }

    public async Task<PagedResult<ChangeDto>> ListChangesAsync(string? site, ChangeKind kind, int page, int pageSize, CancellationToken ct)
    {
        if (kind == ChangeKind.Removed)
        {
            var removed = db.Pages.AsNoTracking().Where(p => p.Status == PageStatus.Removed && p.RemovedAt != null);
            if (!string.IsNullOrWhiteSpace(site))
            {
                removed = removed.Where(p => p.SiteKey == site);
            }

            var totalRemoved = await removed.CountAsync(ct);
            var removedItems = await removed.OrderByDescending(p => p.RemovedAt).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(p => new ChangeDto(p.Id, p.SiteKey, p.Url, p.Title, ChangeKind.Removed, p.CurrentVersionNo, null, p.RemovedAt!.Value, p.LastCrawlId))
                .ToListAsync(ct);
            return new PagedResult<ChangeDto>(removedItems, page, pageSize, totalRemoved);
        }

        var query = from v in db.PageVersions.AsNoTracking()
                    join p in db.Pages.AsNoTracking() on v.PageId equals p.Id
                    select new { v, p };
        query = kind == ChangeKind.New ? query.Where(x => x.v.VersionNo == 1) : query.Where(x => x.v.VersionNo > 1);
        if (!string.IsNullOrWhiteSpace(site))
        {
            query = query.Where(x => x.p.SiteKey == site);
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.v.CrawledAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new ChangeDto(
                x.p.Id, x.p.SiteKey, x.p.Url, x.v.Title, kind, x.v.VersionNo,
                x.v.VersionNo > 1 ? x.v.VersionNo - 1 : null, x.v.CrawledAt, x.v.CrawlId))
            .ToListAsync(ct);
        return new PagedResult<ChangeDto>(items, page, pageSize, total);
    }
}
