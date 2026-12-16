using Microsoft.EntityFrameworkCore;
using Scraper.Application.Abstractions;
using Scraper.Domain.Documents;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Infrastructure.Persistence;

public sealed class ChunkRepository(AppDbContext db) : IChunkRepository
{
    public async Task<(IReadOnlyList<ChunkVector> Items, int Total)> GetCurrentVectorsAsync(string setting, string? site, int take, CancellationToken ct)
    {
        var query = from c in db.PageChunks.AsNoTracking()
                    join e in db.ChunkEmbeddings.AsNoTracking() on c.Id equals e.ChunkId
                    where c.IsCurrent && c.ChunkSetting == setting && (site == null || c.SiteKey == site)
                    select new { c, e };
        var total = await query.CountAsync(ct);
        // Chunk ids are random, so ordering by id is an unbiased sample.
        var rows = await query.OrderBy(x => x.c.Id).Take(take)
            .Select(x => new ChunkVector(x.c.Id, x.c.SiteKey, x.c.SourceUrl, x.c.HeadingPath, x.e.Vector)).ToListAsync(ct);
        return (rows, total);
    }

    public async Task<ChunkDetail?> GetChunkDetailAsync(Guid chunkId, CancellationToken ct) =>
        await (from c in db.PageChunks.AsNoTracking()
               join e in db.ChunkEmbeddings.AsNoTracking() on c.Id equals e.ChunkId
               where c.Id == chunkId
               select new ChunkDetail(c.Id, c.SiteKey, c.SourceUrl, c.HeadingPath, c.Text, c.TokenCount, e.Model, e.Vector))
            .FirstOrDefaultAsync(ct);

    public async Task<ChunkSource?> GetSourceAsync(Guid pageVersionId, CancellationToken ct)
    {
        var source = await QuerySourceAsync(pageVersionId, ct);
        if (source is null)
        {
            return null;
        }

        var links = await db.PageLinks.AsNoTracking().Where(l => l.PageVersionId == pageVersionId)
            .Select(l => new ExtractedLink(l.TargetUrl, l.Text)).ToListAsync(ct);
        return source with { Links = links };
    }

    private async Task<ChunkSource?> QuerySourceAsync(Guid pageVersionId, CancellationToken ct) =>
        await (from v in db.PageVersions.AsNoTracking()
               join p in db.Pages.AsNoTracking() on v.PageId equals p.Id
               where v.Id == pageVersionId
               select new ChunkSource(p.Id, v.Id, v.VersionNo, p.SiteKey, p.Url, v.Title, v.Blocks, v.Fields,
                   p.CurrentVersionId == v.Id && p.Status == PageStatus.Active))
            .FirstOrDefaultAsync(ct);

    public async Task ReplaceChunksAsync(ChunkSource source, string setting, IReadOnlyList<PageChunk> chunks, CancellationToken ct)
    {
        // Immediate statements, so a concurrent duplicate of this job sees either the old or the new set, never a mix.
        await db.PageChunks
            .Where(c => c.PageVersionId == source.PageVersionId && c.ChunkSetting == setting)
            .ExecuteDeleteAsync(ct);

        // Re-indexing: the previous versions' chunks stop being retrieved (they are kept for provenance).
        await db.PageChunks
            .Where(c => c.PageId == source.PageId && c.PageVersionId != source.PageVersionId && c.IsCurrent)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsCurrent, false), ct);

        await db.PageChunks.AddRangeAsync(chunks, ct);
    }

    public async Task<IReadOnlyList<UnindexedVersion>> ListCurrentVersionsAsync(string? site, int take, Func<UnindexedVersion, bool> accept, CancellationToken ct)
    {
        var query = from p in db.Pages.AsNoTracking()
                    join v in db.PageVersions.AsNoTracking() on p.CurrentVersionId equals (Guid?)v.Id
                    where p.Status == PageStatus.Active && (site == null || p.SiteKey == site)
                    orderby p.Url
                    select new UnindexedVersion(v.Id, p.SiteKey, p.Url);

        var found = new List<UnindexedVersion>();
        await foreach (var candidate in query.AsAsyncEnumerable().WithCancellation(ct))
        {
            if (accept(candidate))
            {
                found.Add(candidate);
                if (found.Count >= take)
                {
                    break;
                }
            }
        }

        return found;
    }

    public async Task<IReadOnlyList<ChunkInfo>> GetCurrentChunksByUrlAsync(string url, string setting, CancellationToken ct) =>
        (await db.PageChunks.AsNoTracking()
            .Where(c => c.SourceUrl == url && c.IsCurrent && c.ChunkSetting == setting)
            .OrderBy(c => c.ChunkIndex)
            .Select(c => new { c.Id, c.ChunkIndex, c.HeadingPath, c.TokenCount, c.Text })
            .ToListAsync(ct))
        .Select(c => new ChunkInfo(c.Id, c.ChunkIndex, c.HeadingPath, c.TokenCount, c.Text.Length <= 160 ? c.Text : c.Text[..160]))
        .ToList();

    public async Task<IReadOnlyList<PageChunk>> GetChunksAsync(Guid pageVersionId, string setting, CancellationToken ct) =>
        await db.PageChunks.AsNoTracking()
            .Where(c => c.PageVersionId == pageVersionId && c.ChunkSetting == setting)
            .OrderBy(c => c.ChunkIndex)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PageChunk>> GetChunksWithoutEmbeddingAsync(Guid pageVersionId, string setting, CancellationToken ct) =>
        await db.PageChunks.AsNoTracking()
            .Where(c => c.PageVersionId == pageVersionId && c.ChunkSetting == setting
                        && !db.ChunkEmbeddings.Any(e => e.ChunkId == c.Id))
            .OrderBy(c => c.ChunkIndex)
            .ToListAsync(ct);

    public async Task AddEmbeddingsAsync(IReadOnlyList<ChunkEmbedding> embeddings, CancellationToken ct) =>
        await db.ChunkEmbeddings.AddRangeAsync(embeddings, ct);

    public async Task<IReadOnlyList<UnindexedVersion>> FindVersionsWithoutChunksAsync(
        string setting, DateTimeOffset olderThan, int take, Func<UnindexedVersion, bool> accept, CancellationToken ct)
    {
        var query = from p in db.Pages.AsNoTracking()
                    join v in db.PageVersions.AsNoTracking() on p.CurrentVersionId equals (Guid?)v.Id
                    where p.Status == PageStatus.Active && v.CrawledAt < olderThan
                          && !db.PageChunks.Any(c => c.PageVersionId == v.Id && c.ChunkSetting == setting)
                    orderby v.CrawledAt
                    select new UnindexedVersion(v.Id, p.SiteKey, p.Url);

        // Streamed: stop as soon as enough acceptable versions are found, so pages that are never indexed cannot starve the rest.
        var found = new List<UnindexedVersion>();
        await foreach (var candidate in query.AsAsyncEnumerable().WithCancellation(ct))
        {
            if (accept(candidate))
            {
                found.Add(candidate);
                if (found.Count >= take)
                {
                    break;
                }
            }
        }

        return found;
    }

    public async Task<IReadOnlyList<UnindexedVersion>> FindVersionsWithoutEmbeddingsAsync(string setting, DateTimeOffset olderThan, int take, CancellationToken ct) =>
        await (from c in db.PageChunks.AsNoTracking()
               join p in db.Pages.AsNoTracking() on c.PageId equals p.Id
               where c.IsCurrent && c.ChunkSetting == setting && c.CreatedAt < olderThan
                     && !db.ChunkEmbeddings.Any(e => e.ChunkId == c.Id)
               group c by new { c.PageVersionId, c.SiteKey, c.SourceUrl } into g
               orderby g.Min(x => x.CreatedAt)
               select new UnindexedVersion(g.Key.PageVersionId, g.Key.SiteKey, g.Key.SourceUrl))
            .Take(take)
            .ToListAsync(ct);
}
