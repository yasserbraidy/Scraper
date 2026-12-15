using Microsoft.EntityFrameworkCore;
using Pgvector;
using Scraper.Application.Abstractions;

namespace Scraper.Infrastructure.Persistence;

public sealed class ChunkSearch(AppDbContext db) : IChunkSearch
{
    public async Task<IReadOnlyList<ChunkCandidate>> KeywordAsync(string tsQuery, string? site, string setting, int limit, CancellationToken ct) =>
        (await db.Database.SqlQuery<CandidateRow>(
            $"""
             SELECT c.id AS "ChunkId", c.site_key AS "SiteKey", c.source_url AS "Url", c.heading_path AS "HeadingPath",
                    c.text AS "Text", c.version_no AS "VersionNo", ts_rank_cd(c.search_vector, q)::float8 AS "Score"
             FROM page_chunks c, to_tsquery('english', {tsQuery}) q
             WHERE c.is_current AND c.chunk_setting = {setting} AND c.search_vector @@ q
               AND ({site}::text IS NULL OR c.site_key = {site})
             ORDER BY "Score" DESC, c.id
             LIMIT {limit}
             """).ToListAsync(ct)).Select(r => r.ToCandidate()).ToList();

    public async Task<IReadOnlyList<ChunkCandidate>> VectorAsync(float[] embedding, string? site, string setting, int limit, CancellationToken ct)
    {
        var vector = new Vector(embedding);
        return (await db.Database.SqlQuery<CandidateRow>(
            $"""
             SELECT c.id AS "ChunkId", c.site_key AS "SiteKey", c.source_url AS "Url", c.heading_path AS "HeadingPath",
                    c.text AS "Text", c.version_no AS "VersionNo", (1 - (e.vector <=> {vector}))::float8 AS "Score"
             FROM chunk_embeddings e JOIN page_chunks c ON c.id = e.chunk_id
             WHERE c.is_current AND c.chunk_setting = {setting}
               AND ({site}::text IS NULL OR c.site_key = {site})
             ORDER BY e.vector <=> {vector}, c.id
             LIMIT {limit}
             """).ToListAsync(ct)).Select(r => r.ToCandidate()).ToList();
    }

    public async Task<IReadOnlyList<string>> IndexedSitesAsync(string setting, CancellationToken ct) =>
        await db.PageChunks.AsNoTracking().Where(c => c.IsCurrent && c.ChunkSetting == setting)
            .Select(c => c.SiteKey).Distinct().OrderBy(s => s).ToListAsync(ct);

    private sealed record CandidateRow(Guid ChunkId, string SiteKey, string Url, string HeadingPath, string Text, int VersionNo, double Score)
    {
        public ChunkCandidate ToCandidate() => new(ChunkId, SiteKey, Url, HeadingPath, Text, VersionNo, Score);
    }
}

public sealed class AiUsageReadRepository(AppDbContext db) : IAiUsageReadRepository
{
    private sealed record Row(string Purpose, string Model, DateTimeOffset At, decimal Cost, bool Hit, int In, int Out);

    public async Task<AiUsageReport> GetReportAsync(DateTimeOffset since, CancellationToken ct)
    {
        var rows = (await db.AiUsages.AsNoTracking().Where(u => u.At >= since)
                .Select(u => new { u.Purpose, u.Model, u.At, u.CostUsd, u.CacheHit, u.InputTokens, u.OutputTokens })
                .ToListAsync(ct))
            .Select(u => new Row(u.Purpose.ToString(), u.Model, u.At, u.CostUsd, u.CacheHit, u.InputTokens, u.OutputTokens))
            .ToList();

        static AiTotals Totals(IEnumerable<Row> items)
        {
            var list = items.ToList();
            return new AiTotals(list.Sum(r => r.Cost), list.Count, list.Count(r => r.Hit), list.Sum(r => (long)r.In), list.Sum(r => (long)r.Out));
        }

        static List<AiUsageGroup> Groups(IEnumerable<Row> items, Func<Row, string> key, bool byKey) =>
            (byKey ? items.GroupBy(key).OrderBy(g => g.Key) : items.GroupBy(key).OrderByDescending(g => g.Sum(r => r.Cost)))
            .Select(g => new AiUsageGroup(g.Key, Totals(g))).ToList();

        return new AiUsageReport(
            Totals(rows), Totals(rows.Where(r => !r.Hit)), Totals(rows.Where(r => r.Hit)),
            Groups(rows, r => r.Purpose, false),
            Groups(rows, r => r.Model, false),
            Groups(rows, r => r.At.UtcDateTime.ToString("yyyy-MM-dd"), true));
    }
}
