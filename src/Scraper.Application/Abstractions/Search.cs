namespace Scraper.Application.Abstractions;

/// <summary>A current chunk returned by one of the two retrieval methods, with its provenance and that method's score.</summary>
public sealed record ChunkCandidate(
    Guid ChunkId, string SiteKey, string Url, string HeadingPath, string Text, int VersionNo, double Score);

/// <summary>The two halves of hybrid retrieval. Both only ever return chunks of the page's current version.</summary>
public interface IChunkSearch
{
    /// <summary>Full-text search over chunks. <paramref name="tsQuery"/> is a sanitized <c>to_tsquery</c> expression (terms joined with |).</summary>
    Task<IReadOnlyList<ChunkCandidate>> KeywordAsync(string tsQuery, string? site, string setting, int limit, CancellationToken ct);

    /// <summary>Nearest chunks by cosine similarity (score = 1 - cosine distance).</summary>
    Task<IReadOnlyList<ChunkCandidate>> VectorAsync(float[] embedding, string? site, string setting, int limit, CancellationToken ct);

    /// <summary>Sites that have at least one current chunk (used to make sure multi-source questions see every site).</summary>
    Task<IReadOnlyList<string>> IndexedSitesAsync(string setting, CancellationToken ct);
}

public sealed record AiTotals(decimal CostUsd, long Calls, long CacheHits, long InputTokens, long OutputTokens);
public sealed record AiUsageGroup(string Key, AiTotals Totals);

/// <summary>What indexing and answering cost, split by purpose, model and day.</summary>
public sealed record AiUsageReport(
    AiTotals Total, AiTotals Real, AiTotals Cached,
    IReadOnlyList<AiUsageGroup> ByPurpose, IReadOnlyList<AiUsageGroup> ByModel, IReadOnlyList<AiUsageGroup> ByDay);

public interface IAiUsageReadRepository
{
    Task<AiUsageReport> GetReportAsync(DateTimeOffset since, CancellationToken ct);
}
