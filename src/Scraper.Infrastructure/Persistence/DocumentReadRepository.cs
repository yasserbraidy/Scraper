using System.Net;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Scraper.Application.Abstractions;
using Scraper.Application.Features.Documents;
using Scraper.Domain.Enums;

namespace Scraper.Infrastructure.Persistence;

/// <summary>Read side: projections to DTOs, full-text search with PostgreSQL tsvector + GIN.</summary>
public sealed class DocumentReadRepository(AppDbContext db) : IDocumentReadRepository
{
    private const char MarkStart = '';
    private const char MarkEnd = '';

    public async Task<PagedResult<DocumentListItemDto>> ListAsync(
        string? site, PageStatus? status, string? urlContains, int page, int pageSize, CancellationToken ct)
    {
        var query = from p in db.Pages.AsNoTracking()
                    join v in db.PageVersions.AsNoTracking() on p.CurrentVersionId equals (Guid?)v.Id
                    select new { p, v };

        if (!string.IsNullOrWhiteSpace(site))
        {
            query = query.Where(x => x.p.SiteKey == site);
        }

        if (status is { } s)
        {
            query = query.Where(x => x.p.Status == s);
        }

        if (!string.IsNullOrWhiteSpace(urlContains))
        {
            var term = urlContains.Trim();
            query = query.Where(x => EF.Functions.ILike(x.p.Url, "%" + term.Replace("%", "\\%").Replace("_", "\\_") + "%")
                                     || EF.Functions.ILike(x.v.Title, "%" + term.Replace("%", "\\%").Replace("_", "\\_") + "%"));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(x => x.p.SiteKey).ThenBy(x => x.p.Url)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new DocumentListItemDto(
                x.p.Id, x.p.SiteKey, x.p.Url, x.v.Title, x.p.Status, x.v.VersionNo, x.v.ContentHash, x.v.CrawledAt, x.v.Fields))
            .ToListAsync(ct);

        return new PagedResult<DocumentListItemDto>(items, page, pageSize, total);
    }

    public async Task<DocumentDto?> GetAsync(Guid pageId, CancellationToken ct)
    {
        var row = await (from p in db.Pages.AsNoTracking()
                         where p.Id == pageId
                         join v in db.PageVersions.AsNoTracking() on p.CurrentVersionId equals (Guid?)v.Id
                         select new
                         {
                             p,
                             v,
                             VersionCount = db.PageVersions.Count(x => x.PageId == p.Id),
                             LinkCount = db.PageLinks.Count(l => l.PageVersionId == v.Id)
                         }).FirstOrDefaultAsync(ct);

        return row is null
            ? null
            : new DocumentDto(
                row.p.Id, row.p.SiteKey, row.p.Url, row.v.Title, row.p.Status, row.v.VersionNo, row.VersionCount,
                row.v.ContentHash, row.v.CrawledAt, row.p.FirstSeenAt, row.p.LastSeenAt, row.p.RemovedAt,
                row.v.Blocks, row.v.Fields, row.LinkCount);
    }

    public async Task<IReadOnlyList<DocumentVersionSummaryDto>?> GetVersionsAsync(Guid pageId, CancellationToken ct)
    {
        var page = await db.Pages.AsNoTracking().Where(p => p.Id == pageId).Select(p => new { p.CurrentVersionNo }).FirstOrDefaultAsync(ct);
        if (page is null)
        {
            return null;
        }

        return await db.PageVersions.AsNoTracking()
            .Where(v => v.PageId == pageId)
            .OrderByDescending(v => v.VersionNo)
            .Select(v => new DocumentVersionSummaryDto(v.VersionNo, v.Title, v.ContentHash, v.CrawledAt, v.CrawlId, v.VersionNo == page.CurrentVersionNo))
            .ToListAsync(ct);
    }

    public async Task<DocumentVersionDto?> GetVersionAsync(Guid pageId, int versionNo, CancellationToken ct)
    {
        var current = await db.Pages.AsNoTracking().Where(p => p.Id == pageId).Select(p => (int?)p.CurrentVersionNo).FirstOrDefaultAsync(ct);
        if (current is null)
        {
            return null;
        }

        return await db.PageVersions.AsNoTracking()
            .Where(v => v.PageId == pageId && v.VersionNo == versionNo)
            .Select(v => new DocumentVersionDto(
                v.PageId, v.VersionNo, v.Title, v.ContentHash, v.CrawledAt, v.CrawlId, v.VersionNo == current, v.Blocks, v.Fields))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<DocumentLinksDto?> GetLinksAsync(Guid pageId, CancellationToken ct)
    {
        var page = await db.Pages.AsNoTracking().Where(p => p.Id == pageId)
            .Select(p => new { p.Id, p.UrlHash, p.CurrentVersionId }).FirstOrDefaultAsync(ct);
        if (page is null)
        {
            return null;
        }

        var links = await db.PageLinks.AsNoTracking()
            .Where(l => l.PageVersionId == page.CurrentVersionId)
            .Select(l => new { l.TargetUrl, l.TargetUrlHash, l.Text })
            .ToListAsync(ct);

        var hashes = links.Select(l => l.TargetUrlHash).Distinct().ToList();
        var targets = (await db.Pages.AsNoTracking()
                .Where(p => hashes.Contains(p.UrlHash))
                .Select(p => new { p.Id, p.UrlHash, p.Title })
                .ToListAsync(ct))
            .GroupBy(p => p.UrlHash).ToDictionary(g => g.Key, g => g.First());

        var outgoing = links.Select(l => targets.TryGetValue(l.TargetUrlHash, out var t)
                ? new OutgoingLinkDto(l.TargetUrl, l.Text, t.Id, t.Title)
                : new OutgoingLinkDto(l.TargetUrl, l.Text, null, null))
            .ToList();

        var incoming = await (from l in db.PageLinks.AsNoTracking()
                              where l.TargetUrlHash == page.UrlHash
                              join sp in db.Pages.AsNoTracking() on (Guid?)l.PageVersionId equals sp.CurrentVersionId
                              where sp.Id != page.Id
                              select new IncomingLinkDto(sp.Id, sp.Url, sp.Title, l.Text))
            .Take(500).ToListAsync(ct);

        return new DocumentLinksDto(outgoing, incoming);
    }

    public async Task<PagedResult<SearchHitDto>> SearchAsync(string query, string? site, int page, int pageSize, CancellationToken ct)
    {
        var offset = (page - 1) * pageSize;

        // websearch_to_tsquery accepts plain user input ("quoted phrase", -exclusion, or) without raising syntax errors.
        // A generated tsvector column with a GIN index backs the @@ match; ts_headline builds the snippets.
        var total = await db.Database.SqlQuery<int>(
            $"""
            SELECT count(*)::int AS "Value"
            FROM pages p
            JOIN page_versions v ON v.id = p.current_version_id,
                 websearch_to_tsquery('english', {query}) q
            WHERE p.status = 'Active' AND v.search_vector @@ q
              AND ({site}::text IS NULL OR p.site_key = {site})
            """).SingleAsync(ct);

        var rows = await db.Database.SqlQuery<SearchRow>(
            $"""
            SELECT p.id AS "DocumentId", p.site_key AS "Site", p.url AS "Url", v.title AS "Title",
                   ts_headline('english', v.plain_text, q,
                       'StartSel=' || chr(57344) || ', StopSel=' || chr(57345) || ', MaxFragments=2, MaxWords=32, MinWords=12, FragmentDelimiter=" … "') AS "Snippet",
                   ts_rank_cd(v.search_vector, q)::float8 AS "Rank",
                   v.version_no AS "Version", v.crawled_at AS "CrawledAt"
            FROM pages p
            JOIN page_versions v ON v.id = p.current_version_id,
                 websearch_to_tsquery('english', {query}) q
            WHERE p.status = 'Active' AND v.search_vector @@ q
              AND ({site}::text IS NULL OR p.site_key = {site})
            ORDER BY "Rank" DESC, p.id
            LIMIT {pageSize} OFFSET {offset}
            """).ToListAsync(ct);

        var hits = rows.Select(r => new SearchHitDto(
                r.DocumentId, r.Site, r.Url, r.Title, ToSafeSnippet(r.Snippet), r.Rank, r.Version, r.CrawledAt))
            .ToList();
        return new PagedResult<SearchHitDto>(hits, page, pageSize, total);
    }

    /// <summary>Escape everything the page said, then re-introduce only our own highlight markers as &lt;mark&gt;.</summary>
    internal static string ToSafeSnippet(string headline) =>
        WebUtility.HtmlEncode(headline)
            .Replace(MarkStart.ToString(), "<mark>", StringComparison.Ordinal)
            .Replace(MarkEnd.ToString(), "</mark>", StringComparison.Ordinal);

    public async IAsyncEnumerable<DocumentExportDto> ExportAsync(string? site, [EnumeratorCancellation] CancellationToken ct)
    {
        const int batchSize = 50;
        for (var offset = 0; ; offset += batchSize)
        {
            var query = db.Pages.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(site))
            {
                query = query.Where(p => p.SiteKey == site);
            }

            var pages = await query.OrderBy(p => p.SiteKey).ThenBy(p => p.Url).Skip(offset).Take(batchSize).ToListAsync(ct);
            if (pages.Count == 0)
            {
                yield break;
            }

            var ids = pages.Select(p => p.Id).ToList();
            var versions = (await db.PageVersions.AsNoTracking().Where(v => ids.Contains(v.PageId)).OrderBy(v => v.VersionNo).ToListAsync(ct))
                .GroupBy(v => v.PageId).ToDictionary(g => g.Key, g => g.ToList());

            foreach (var p in pages)
            {
                var list = versions.GetValueOrDefault(p.Id) ?? [];
                yield return new DocumentExportDto(
                    p.Id, p.SiteKey, p.Url, p.Status, p.CurrentVersionNo,
                    list.Select(v => new DocumentVersionDto(
                        p.Id, v.VersionNo, v.Title, v.ContentHash, v.CrawledAt, v.CrawlId, v.VersionNo == p.CurrentVersionNo, v.Blocks, v.Fields)).ToList());
            }
        }
    }

    private sealed record SearchRow(
        Guid DocumentId, string Site, string Url, string Title, string Snippet, double Rank, int Version, DateTimeOffset CrawledAt);
}
