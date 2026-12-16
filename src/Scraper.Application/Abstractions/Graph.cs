using Scraper.Domain.Entities;
using Scraper.Domain.Graph;

namespace Scraper.Application.Abstractions;

/// <summary>One edge to store, with both endpoints already resolved to identity keys and the evidence that states it.</summary>
public sealed record GraphEdgeWrite(
    ResolvedEntity Source, ResolvedEntity Target, string EdgeType, string PropertiesJson,
    Guid ChunkId, string SourceUrl, string Span);

public sealed record GraphLogWrite(Guid? ChunkId, string Status, string? Error);

public sealed record GraphNodeDto(Guid Id, string Type, string Name, int Depth);
public sealed record GraphEvidenceDto(Guid ChunkId, string Url, string Span);
public sealed record GraphEdgeDto(Guid Id, Guid Source, Guid Target, string Type, string Properties, int Depth, IReadOnlyList<GraphEvidenceDto> Evidence);

/// <param name="Seeds">The nodes the question was linked to (depth 0).</param>
public sealed record SubgraphDto(IReadOnlyList<GraphNodeDto> Nodes, IReadOnlyList<GraphEdgeDto> Edges, IReadOnlyList<Guid> Seeds);

public sealed record GraphNodeHit(Guid Id, string Type, string Name, int Degree);

public sealed record GraphStats(long Nodes, long Edges, long Evidence, IReadOnlyDictionary<string, long> NodesByType, IReadOnlyDictionary<string, long> EdgesByType, long Merges);

public sealed record GraphMergeSample(string Type, string Node, string Merged, string Rule);

public sealed record GraphNodeCandidate(string Key, string Name);

public sealed record GraphNodeToEmbed(Guid Id, string Type, string Name);

public interface IGraphRepository
{
    /// <summary>Existing nodes of this type whose name might be the same entity as <paramref name="key"/>: the node with that exact key (if any) and nodes sharing a word with it.</summary>
    Task<IReadOnlyList<GraphNodeCandidate>> FindMergeCandidatesAsync(string type, string key, int take, CancellationToken ct);

    /// <summary>Nodes that have no embedding yet (new nodes), oldest first.</summary>
    Task<IReadOnlyList<GraphNodeToEmbed>> GetNodesWithoutEmbeddingAsync(int take, CancellationToken ct);

    Task SetNodeEmbeddingsAsync(IReadOnlyList<(Guid NodeId, float[] Vector)> embeddings, CancellationToken ct);

    /// <summary>Nodes whose embedding is within <paramref name="maxDistance"/> (cosine) of the vector, closest first: entity linking when no name matches.</summary>
    Task<IReadOnlyList<GraphNodeHit>> LinkByVectorAsync(float[] vector, double maxDistance, int take, CancellationToken ct);

    /// <summary>
    /// Stores what was extracted from one page version, atomically and idempotently: the version's previous evidence is
    /// replaced, nodes are found or created by (type, key), then evidence of superseded chunks is dropped and edges and
    /// nodes left without evidence are deleted. Running it twice leaves the same graph.
    /// </summary>
    Task ApplyVersionAsync(Guid pageVersionId, IReadOnlyList<GraphEdgeWrite> edges, IReadOnlyList<GraphLogWrite> logs, CancellationToken ct);

    /// <summary>Drops evidence of non-current chunks, then edges without evidence, then nodes without edges.</summary>
    Task PruneAsync(CancellationToken ct);

    /// <summary>Current versions that have chunks but no extraction record yet.</summary>
    Task<IReadOnlyList<UnindexedVersion>> FindVersionsWithoutExtractionAsync(string setting, DateTimeOffset olderThan, int take, CancellationToken ct);

    /// <summary>Nodes whose any alias occurs in the question (both given in normalized form), longest names first.</summary>
    Task<IReadOnlyList<GraphNodeHit>> LinkEntitiesAsync(string normalizedQuestion, int take, CancellationToken ct);

    /// <summary>Typo-tolerant version of <see cref="LinkEntitiesAsync"/>: nodes with an alias a few edits away from a word of the text, nearest first.</summary>
    Task<IReadOnlyList<GraphNodeHit>> LinkFuzzyAsync(string normalizedText, int take, CancellationToken ct);

    /// <summary>Recursive traversal from the seeds, up to <paramref name="depth"/> hops, in both edge directions, at most <paramref name="maxEdges"/> edges.</summary>
    Task<SubgraphDto> TraverseAsync(IReadOnlyList<Guid> seeds, int depth, int maxEdges, CancellationToken ct);

    Task<IReadOnlyList<GraphNodeHit>> SearchNodesAsync(string text, string? type, int take, CancellationToken ct);
    Task<GraphStats> GetStatsAsync(CancellationToken ct);
    Task<IReadOnlyList<GraphMergeSample>> SampleMergesAsync(int take, CancellationToken ct);
}
