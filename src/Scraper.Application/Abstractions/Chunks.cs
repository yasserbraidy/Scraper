using Scraper.Domain.Documents;
using Scraper.Domain.Entities;

namespace Scraper.Application.Abstractions;

/// <summary>A page version as the chunker needs it.</summary>
public sealed record ChunkSource(
    Guid PageId, Guid PageVersionId, int VersionNo, string SiteKey, string Url, string Title,
    IReadOnlyList<ContentBlock> Blocks, IReadOnlyDictionary<string, string> Fields, bool IsCurrentVersion);

/// <summary>A current page version that has not been fully indexed yet (found by the reconciler).</summary>
public sealed record UnindexedVersion(Guid PageVersionId, string SiteKey, string Url);

public interface IChunkRepository
{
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
