using Scraper.Domain.Documents;
using Scraper.Domain.Entities;

namespace Scraper.Application.Abstractions;

/// <summary>A page version as the chunker needs it.</summary>
public sealed record ChunkSource(
    Guid PageId, Guid PageVersionId, int VersionNo, string SiteKey, string Url, string Title,
    IReadOnlyList<ContentBlock> Blocks, IReadOnlyDictionary<string, string> Fields, bool IsCurrentVersion,
    IReadOnlyList<ExtractedLink>? Links = null);

/// <summary>A current page version that has not been fully indexed yet (found by the reconciler).</summary>
public sealed record UnindexedVersion(Guid PageVersionId, string SiteKey, string Url);

/// <summary>A current chunk, as listed for evaluation gold sets and debugging.</summary>
public sealed record ChunkInfo(Guid ChunkId, int ChunkIndex, string HeadingPath, int TokenCount, string Preview);

/// <summary>A current chunk with its embedding, for the vector-space map.</summary>
public sealed record ChunkVector(Guid ChunkId, string SiteKey, string Url, string HeadingPath, float[] Vector);

/// <summary>One chunk in full: its text and its embedding.</summary>
public sealed record ChunkDetail(Guid ChunkId, string SiteKey, string Url, string HeadingPath, string Text, int TokenCount, string Model, float[] Vector);

public interface IChunkRepository
{
    /// <summary>Up to <paramref name="take"/> current embedded chunks of a setting (optionally one site), and how many there are in all.</summary>
    Task<(IReadOnlyList<ChunkVector> Items, int Total)> GetCurrentVectorsAsync(string setting, string? site, int take, CancellationToken ct);

    Task<ChunkDetail?> GetChunkDetailAsync(Guid chunkId, CancellationToken ct);

    /// <summary>All active pages' current versions (optionally one site) that pass <paramref name="accept"/>, at most <paramref name="take"/>. Used to re-index everything.</summary>
    Task<IReadOnlyList<UnindexedVersion>> ListCurrentVersionsAsync(string? site, int take, Func<UnindexedVersion, bool> accept, CancellationToken ct);

    /// <summary>The current chunks of the page with this URL, in order.</summary>
    Task<IReadOnlyList<ChunkInfo>> GetCurrentChunksByUrlAsync(string url, string setting, CancellationToken ct);

    Task<ChunkSource?> GetSourceAsync(Guid pageVersionId, CancellationToken ct);

    /// <summary>
    /// Replaces the chunks of (version, setting) and makes them the page's current chunks: the chunks of every other
    /// version of the page stop being retrieved. Idempotent: running it twice leaves one set of chunks.
    /// </summary>
    Task ReplaceChunksAsync(ChunkSource source, string setting, IReadOnlyList<PageChunk> chunks, CancellationToken ct);

    /// <summary>All chunks of a version for a setting, in order.</summary>
    Task<IReadOnlyList<PageChunk>> GetChunksAsync(Guid pageVersionId, string setting, CancellationToken ct);

    Task<IReadOnlyList<PageChunk>> GetChunksWithoutEmbeddingAsync(Guid pageVersionId, string setting, CancellationToken ct);
    Task AddEmbeddingsAsync(IReadOnlyList<ChunkEmbedding> embeddings, CancellationToken ct);

    /// <summary>
    /// Current versions of active pages, older than <paramref name="olderThan"/>, with no chunks for <paramref name="setting"/>,
    /// oldest first, for which <paramref name="accept"/> is true (pages that are not indexed at all, such as listing pages,
    /// are filtered out so they cannot crowd out the rest). At most <paramref name="take"/> are returned.
    /// </summary>
    Task<IReadOnlyList<UnindexedVersion>> FindVersionsWithoutChunksAsync(
        string setting, DateTimeOffset olderThan, int take, Func<UnindexedVersion, bool> accept, CancellationToken ct);

    /// <summary>Current versions that have chunks but at least one chunk without an embedding.</summary>
    Task<IReadOnlyList<UnindexedVersion>> FindVersionsWithoutEmbeddingsAsync(string setting, DateTimeOffset olderThan, int take, CancellationToken ct);
}
