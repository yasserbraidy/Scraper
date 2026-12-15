using Scraper.Domain.Common;

namespace Scraper.Domain.Entities;

/// <summary>
/// A retrievable passage of one page version, with its provenance (page, version, source URL, heading path). Chunks of a
/// superseded version stay in the table for provenance but are no longer current, so retrieval never returns them.
/// </summary>
public sealed class PageChunk : Entity
{
    private PageChunk() { }

    public Guid PageId { get; private set; }
    public Guid PageVersionId { get; private set; }
    public int VersionNo { get; private set; }
    public int ChunkIndex { get; private set; }
    public string SiteKey { get; private set; } = string.Empty;
    public string SourceUrl { get; private set; } = string.Empty;
    public string HeadingPath { get; private set; } = string.Empty;
    public string Text { get; private set; } = string.Empty;
    public int TokenCount { get; private set; }

    /// <summary>Hash of the embedded text (heading path + text): the content-hash cache key's input.</summary>
    public string ContentHash { get; private set; } = string.Empty;

    /// <summary>Name of the chunking setting that produced the chunk (the two settings are compared in the evaluation).</summary>
    public string ChunkSetting { get; private set; } = string.Empty;

    /// <summary>True while the chunk belongs to the page's current version.</summary>
    public bool IsCurrent { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The page has a newer version: this chunk is kept for provenance but is no longer retrieved.</summary>
    public void Supersede() => IsCurrent = false;

    public static PageChunk Create(
        Guid pageId, Guid pageVersionId, int versionNo, int chunkIndex, string siteKey, string sourceUrl,
        string headingPath, string text, int tokenCount, string contentHash, string chunkSetting, DateTimeOffset now) => new()
        {
            PageId = pageId,
            PageVersionId = pageVersionId,
            VersionNo = versionNo,
            ChunkIndex = chunkIndex,
            SiteKey = siteKey,
            SourceUrl = sourceUrl,
            HeadingPath = headingPath,
            Text = text,
            TokenCount = tokenCount,
            ContentHash = contentHash,
            ChunkSetting = chunkSetting,
            IsCurrent = true,
            CreatedAt = now
        };
}

/// <summary>The embedding of one chunk. The vector length is fixed by the migration (<see cref="Dimensions"/>).</summary>
public sealed class ChunkEmbedding
{
    private ChunkEmbedding() { }

    /// <summary>Length of the stored vector. Changing the embedding dimension needs a migration and a re-embed.</summary>
    public const int Dimensions = 1536;

    public Guid ChunkId { get; private set; }
    public string Model { get; private set; } = string.Empty;
    public float[] Vector { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; }

    public static ChunkEmbedding Create(Guid chunkId, string model, float[] vector, DateTimeOffset now) => new()
    {
        ChunkId = chunkId,
        Model = model,
        Vector = vector,
        CreatedAt = now
    };
}
