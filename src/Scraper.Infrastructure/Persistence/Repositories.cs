using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scraper.Application.Abstractions;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Infrastructure.Persistence;

public sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new DataConflictException("A concurrent update changed the same row.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DataConflictException("A unique constraint was violated by a concurrent writer.", ex);
        }
    }

    public void DiscardChanges() => db.ChangeTracker.Clear();
}

public sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> GetByEmailAsync(string email, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct) => db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task AddAsync(User user, CancellationToken ct) => await db.Users.AddAsync(user, ct);
}

public sealed class RefreshTokenRepository(AppDbContext db) : IRefreshTokenRepository
{
    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken ct) =>
        db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task AddAsync(RefreshToken token, CancellationToken ct) => await db.RefreshTokens.AddAsync(token, ct);
}

public sealed class CrawlRepository(AppDbContext db) : ICrawlRepository
{
    public async Task AddAsync(Crawl crawl, CancellationToken ct) => await db.Crawls.AddAsync(crawl, ct);

    public Task<Crawl?> GetAsync(Guid id, CancellationToken ct) => db.Crawls.FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<Crawl>> ListRunningAsync(CancellationToken ct) =>
        await db.Crawls.AsNoTracking().Where(c => c.Status == CrawlStatus.Running).ToListAsync(ct);

    public async Task<(IReadOnlyList<Crawl> Items, int Total)> ListAsync(string? siteKey, int page, int pageSize, CancellationToken ct)
    {
        var query = db.Crawls.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(siteKey))
        {
            query = query.Where(c => c.SiteKey == siteKey);
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(c => c.StartedAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return (items, total);
    }

    public Task MarkLimitReachedAsync(Guid crawlId, CancellationToken ct) =>
        db.Crawls.Where(c => c.Id == crawlId && !c.LimitReached)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.LimitReached, true), ct);

    public async Task<bool> TryCompleteAsync(Guid crawlId, DateTimeOffset now, CancellationToken ct) =>
        await db.Crawls.Where(c => c.Id == crawlId && c.Status == CrawlStatus.Running)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.Status, CrawlStatus.Completed)
                .SetProperty(c => c.FinishedAt, now), ct) > 0;
}

public sealed class CrawlUrlRepository(AppDbContext db) : ICrawlUrlRepository
{
    public Task<CrawlUrl?> GetAsync(Guid crawlId, string urlHash, CancellationToken ct) =>
        db.CrawlUrls.FirstOrDefaultAsync(u => u.CrawlId == crawlId && u.UrlHash == urlHash, ct);

    public async Task<bool> AddIfAbsentAsync(CrawlUrl url, CancellationToken ct)
    {
        var status = url.Status.ToString();
        var outcome = url.Outcome.ToString();
        var rows = await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO crawl_urls (crawl_id, url_hash, url, depth, status, attempts, outcome, created_at, updated_at)
            VALUES ({url.CrawlId}, {url.UrlHash}, {url.Url}, {url.Depth}, {status}, {url.Attempts}, {outcome}, {url.CreatedAt}, {url.UpdatedAt})
            ON CONFLICT (crawl_id, url_hash) DO NOTHING
            """,
            ct);
        return rows > 0;
    }

    public async Task<IReadOnlyList<CrawlStatusCount>> CountByStatusAsync(Guid crawlId, CancellationToken ct) =>
        await db.CrawlUrls.AsNoTracking().Where(u => u.CrawlId == crawlId)
            .GroupBy(u => u.Status).Select(g => new CrawlStatusCount(g.Key, g.Count())).ToListAsync(ct);

    public async Task<IReadOnlyList<CrawlOutcomeCount>> CountByOutcomeAsync(Guid crawlId, CancellationToken ct) =>
        await db.CrawlUrls.AsNoTracking().Where(u => u.CrawlId == crawlId && u.Outcome != PageOutcome.None)
            .GroupBy(u => u.Outcome).Select(g => new CrawlOutcomeCount(g.Key, g.Count())).ToListAsync(ct);

    public Task<int> CountNonTerminalAsync(Guid crawlId, CancellationToken ct) =>
        db.CrawlUrls.CountAsync(
            u => u.CrawlId == crawlId
                 && (u.Status == CrawlUrlStatus.Queued || u.Status == CrawlUrlStatus.Processing || u.Status == CrawlUrlStatus.Retrying),
            ct);

    public async Task<IReadOnlyList<CrawlUrl>> ListProblemsAsync(Guid crawlId, int take, CancellationToken ct) =>
        await db.CrawlUrls.AsNoTracking()
            .Where(u => u.CrawlId == crawlId && u.LastError != null)
            .OrderByDescending(u => u.UpdatedAt).Take(take).ToListAsync(ct);

    public async Task<IReadOnlyList<CrawlUrl>> ListStaleQueuedAsync(Guid crawlId, DateTimeOffset olderThan, int take, CancellationToken ct) =>
        await db.CrawlUrls.AsNoTracking()
            .Where(u => u.CrawlId == crawlId && u.UpdatedAt < olderThan
                        && (u.Status == CrawlUrlStatus.Queued || u.Status == CrawlUrlStatus.Retrying))
            .OrderBy(u => u.UpdatedAt).Take(take).ToListAsync(ct);
}

public sealed class PageRepository(AppDbContext db) : IPageRepository
{
    public Task<Page?> GetByUrlHashAsync(string siteKey, string urlHash, CancellationToken ct) =>
        db.Pages.FirstOrDefaultAsync(p => p.SiteKey == siteKey && p.UrlHash == urlHash, ct);

    public async Task AddAsync(Page page, CancellationToken ct) => await db.Pages.AddAsync(page, ct);

    public async Task AddVersionAsync(PageVersion version, CancellationToken ct) => await db.PageVersions.AddAsync(version, ct);

    public async Task<IReadOnlyList<string>> GetCurrentLinkTargetsAsync(Guid pageId, CancellationToken ct) =>
        await (from p in db.Pages.AsNoTracking()
               where p.Id == pageId
               join l in db.PageLinks.AsNoTracking() on p.CurrentVersionId equals (Guid?)l.PageVersionId
               select l.TargetUrl).Distinct().ToListAsync(ct);

    public Task<int> MarkUnseenAsRemovedAsync(string siteKey, Guid crawlId, DateTimeOffset now, CancellationToken ct) =>
        db.Pages.Where(p => p.SiteKey == siteKey && p.Status == PageStatus.Active
                            && (p.LastCrawlId == null || p.LastCrawlId != crawlId))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PageStatus.Removed).SetProperty(p => p.RemovedAt, now), ct);
}

public sealed class RawPageRepository(AppDbContext db) : IRawPageRepository
{
    public async Task UpsertAsync(RawPage page, CancellationToken ct)
    {
        var existing = await db.RawPages.FirstOrDefaultAsync(r => r.CrawlId == page.CrawlId && r.UrlHash == page.UrlHash, ct);
        if (existing is null)
        {
            await db.RawPages.AddAsync(page, ct);
        }
        else
        {
            existing.Overwrite(page);
            if (page.PageId is { } pageId)
            {
                existing.LinkToPage(pageId);
            }
        }
    }

    public Task<RawPage?> GetLatestForPageAsync(Guid pageId, CancellationToken ct) =>
        db.RawPages.AsNoTracking()
            .Where(r => r.PageId == pageId && r.StatusCode >= 200 && r.StatusCode < 300)
            .OrderByDescending(r => r.FetchedAt)
            .FirstOrDefaultAsync(ct);
}

public sealed class DeadLetterRepository(AppDbContext db) : IDeadLetterRepository
{
    public Task<DeadLetterJob?> GetAsync(Guid id, CancellationToken ct) => db.DeadLetterJobs.FirstOrDefaultAsync(d => d.Id == id, ct);

    public Task<DeadLetterJob?> GetByJobAsync(Guid crawlId, string urlHash, CancellationToken ct) =>
        db.DeadLetterJobs.FirstOrDefaultAsync(d => d.CrawlId == crawlId && d.UrlHash == urlHash, ct);

    public async Task AddAsync(DeadLetterJob job, CancellationToken ct) => await db.DeadLetterJobs.AddAsync(job, ct);

    public async Task<(IReadOnlyList<DeadLetterJob> Items, int Total)> ListAsync(DeadLetterStatus? status, int page, int pageSize, CancellationToken ct)
    {
        var query = db.DeadLetterJobs.AsNoTracking().AsQueryable();
        if (status is { } s)
        {
            query = query.Where(d => d.Status == s);
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(d => d.FailedAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return (items, total);
    }
}
