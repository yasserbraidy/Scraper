using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Scraper.Application.Abstractions;
using Scraper.Application.Features.Graph;
using Scraper.Domain.Graph;

namespace Scraper.Infrastructure.Persistence;

/// <summary>
/// The knowledge graph in PostgreSQL (kg_node, kg_alias, kg_edge, kg_evidence). Writes are plain SQL in one transaction guarded
/// by an advisory lock, so two workers never prune and insert at the same time; reads use WITH RECURSIVE for traversal.
/// </summary>
public sealed class GraphRepository(AppDbContext db, TimeProvider clock) : IGraphRepository
{
    private const long WriteLock = 7701;

    private sealed record NodeRow(Guid Id, string Name);
    private sealed record IdRow(Guid Value);
    private sealed record EdgeRow(Guid Id, Guid SourceId, Guid TargetId, string Type, string Props);
    private sealed record EdgeDepthRow(Guid EdgeId, int Depth);
    private sealed record SeedEdgeRow(Guid Seed, Guid EdgeId, int Depth, int Rank);
    private sealed record EvidenceRow(Guid EdgeId, Guid ChunkId, string SourceUrl, string Span);
    private sealed record NodeInfoRow(Guid Id, string Type, string Name);
    private sealed record HitRow(Guid Id, string Type, string Name, int Degree);
    private sealed record AliasRow(Guid NodeId, string Normalized);
    private sealed record CountRow(string Key, long Count);
    private sealed record TotalRow(long Value);
    private sealed record MergeRow(string Type, string Node, string Merged, string Rule);
    private sealed record VersionRow(Guid PageVersionId, string SiteKey, string Url);

    // The context uses a retrying execution strategy, which refuses a transaction opened outside it: the whole unit of work runs
    // inside the strategy (and is retried as a whole after a transient failure).
    public Task ApplyVersionAsync(Guid pageVersionId, IReadOnlyList<GraphEdgeWrite> edges, IReadOnlyList<GraphLogWrite> logs, CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(() => ApplyVersionCoreAsync(pageVersionId, edges, logs, ct));

    private async Task ApplyVersionCoreAsync(Guid pageVersionId, IReadOnlyList<GraphEdgeWrite> edges, IReadOnlyList<GraphLogWrite> logs, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({WriteLock})", ct);

        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM kg_evidence WHERE page_version_id = {pageVersionId}", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM kg_extraction_log WHERE page_version_id = {pageVersionId}", ct);
        var now = clock.GetUtcNow();
        foreach (var log in logs)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO kg_extraction_log (id, page_version_id, chunk_id, status, error, created_at) VALUES ({Guid.NewGuid()}, {pageVersionId}, {log.ChunkId}, {log.Status}, {log.Error}, {now})", ct);
        }

        var nodeIds = new Dictionary<(string Type, string Key), Guid>();
        async Task<Guid> NodeAsync(ResolvedEntity entity)
        {
            if (nodeIds.TryGetValue((entity.Type, entity.Key), out var known))
            {
                return known;
            }

            var row = (await db.Database.SqlQuery<NodeRow>(
                $"""
                 INSERT INTO kg_node (id, type, key, name, created_at) VALUES ({Guid.NewGuid()}, {entity.Type}, {entity.Key}, {entity.Display}, {now})
                 ON CONFLICT (type, key) DO UPDATE SET key = EXCLUDED.key
                 RETURNING id AS "Id", name AS "Name"
                 """).ToListAsync(ct)).Single();

            var normalized = EntityResolver.NormalizeText(entity.Display);
            var inserted = await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO kg_alias (id, node_id, alias, normalized) VALUES ({Guid.NewGuid()}, {row.Id}, {entity.Display}, {normalized})
                 ON CONFLICT (node_id, normalized) DO NOTHING
                 """, ct);

            // A new spelling attached to an existing node is a merge: log it with the rule that allowed it.
            if (inserted == 1 && !string.Equals(EntityResolver.NormalizeText(row.Name), normalized, StringComparison.Ordinal))
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO kg_merge_log (id, node_id, merged_name, rule, created_at) VALUES ({Guid.NewGuid()}, {row.Id}, {entity.Display}, {entity.Rule}, {now})", ct);
            }

            // The identity key (company without its legal suffix, the canonical skill name) is an alias too, so a question that
            // says "Acme" finds "Acme GmbH". Job keys are URLs and are not matched against questions.
            if (entity.Type != NodeTypes.Job && !string.Equals(entity.Key, normalized, StringComparison.Ordinal))
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                     INSERT INTO kg_alias (id, node_id, alias, normalized) VALUES ({Guid.NewGuid()}, {row.Id}, {entity.Key}, {EntityResolver.NormalizeText(entity.Key)})
                     ON CONFLICT (node_id, normalized) DO NOTHING
                     """, ct);
            }

            nodeIds[(entity.Type, entity.Key)] = row.Id;
            return row.Id;
        }

        foreach (var e in edges)
        {
            var source = await NodeAsync(e.Source);
            var target = await NodeAsync(e.Target);
            var edgeId = (await db.Database.SqlQuery<IdRow>(
                $"""
                 INSERT INTO kg_edge (id, source_id, target_id, type, properties) VALUES ({Guid.NewGuid()}, {source}, {target}, {e.EdgeType}, {e.PropertiesJson}::jsonb)
                 ON CONFLICT (source_id, target_id, type) DO UPDATE SET properties = EXCLUDED.properties
                 RETURNING id AS "Value"
                 """).ToListAsync(ct)).Single().Value;

            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO kg_evidence (id, edge_id, chunk_id, page_version_id, source_url, span) VALUES ({Guid.NewGuid()}, {edgeId}, {e.ChunkId}, {pageVersionId}, {e.SourceUrl}, {e.Span})", ct);
        }

        await PruneCoreAsync(ct);
        await tx.CommitAsync(ct);
    }

    public Task PruneAsync(CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(() => PruneInTransactionAsync(ct));

    private async Task PruneInTransactionAsync(CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({WriteLock})", ct);
        await PruneCoreAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task PruneCoreAsync(CancellationToken ct)
    {
        // 1. evidence of chunks that are no longer current (the page has a newer version)
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM kg_evidence v USING page_chunks c WHERE c.id = v.chunk_id AND NOT c.is_current", ct);
        // 2. edges that lost their last evidence
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM kg_edge e WHERE NOT EXISTS (SELECT 1 FROM kg_evidence v WHERE v.edge_id = e.id)", ct);
        // 3. nodes left with no edge
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM kg_node n WHERE NOT EXISTS (SELECT 1 FROM kg_edge e WHERE e.source_id = n.id OR e.target_id = n.id)", ct);
    }

    public async Task<IReadOnlyList<UnindexedVersion>> FindVersionsWithoutExtractionAsync(string setting, DateTimeOffset olderThan, int take, CancellationToken ct) =>
        (await db.Database.SqlQuery<VersionRow>(
            $"""
             SELECT DISTINCT c.page_version_id AS "PageVersionId", c.site_key AS "SiteKey", c.source_url AS "Url"
             FROM page_chunks c
             WHERE c.is_current AND c.chunk_setting = {setting} AND c.created_at < {olderThan}
               AND NOT EXISTS (SELECT 1 FROM kg_extraction_log l WHERE l.page_version_id = c.page_version_id)
             LIMIT {take}
             """).ToListAsync(ct)).Select(r => new UnindexedVersion(r.PageVersionId, r.SiteKey, r.Url)).ToList();

    public async Task<IReadOnlyList<GraphNodeHit>> LinkEntitiesAsync(string normalizedQuestion, int take, CancellationToken ct) =>
        (await db.Database.SqlQuery<HitRow>(
            $"""
             SELECT n.id AS "Id", n.type AS "Type", n.name AS "Name",
                    (SELECT count(*) FROM kg_edge e WHERE e.source_id = n.id OR e.target_id = n.id)::int AS "Degree"
             FROM kg_node n
             WHERE n.id IN (SELECT a.node_id FROM kg_alias a
                            WHERE length(a.normalized) >= 3 AND position(' ' || a.normalized || ' ' in ' ' || {normalizedQuestion} || ' ') > 0)
             ORDER BY length(n.name) DESC, n.name
             LIMIT {take}
             """).ToListAsync(ct)).Select(r => new GraphNodeHit(r.Id, r.Type, r.Name, r.Degree)).ToList();

    public async Task<IReadOnlyList<GraphNodeHit>> LinkFuzzyAsync(string normalizedText, int take, CancellationToken ct)
    {
        // The alias table is small (one row per name of a node), so the comparison is done in memory.
        var aliases = await db.Database.SqlQuery<AliasRow>(
            $"""SELECT a.node_id AS "NodeId", a.normalized AS "Normalized" FROM kg_alias a WHERE length(a.normalized) >= {AliasMatcher.MinLength}""").ToListAsync(ct);
        var ids = AliasMatcher.Match(normalizedText, aliases.Select(a => (a.NodeId, a.Normalized))).Take(take).ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        var hits = (await db.Database.SqlQuery<HitRow>(
            $"""
             SELECT n.id AS "Id", n.type AS "Type", n.name AS "Name",
                    (SELECT count(*) FROM kg_edge e WHERE e.source_id = n.id OR e.target_id = n.id)::int AS "Degree"
             FROM kg_node n WHERE n.id = ANY({ids})
             """).ToListAsync(ct)).Select(r => new GraphNodeHit(r.Id, r.Type, r.Name, r.Degree)).ToDictionary(h => h.Id);
        return ids.Where(hits.ContainsKey).Select(i => hits[i]).ToList();
    }

    public async Task<SubgraphDto> TraverseAsync(IReadOnlyList<Guid> seeds, int depth, int maxEdges, CancellationToken ct)
    {
        var seedArray = seeds.ToArray();
        // Every seed is walked on its own and keeps its nearest maxEdges edges; GraphRanking.FairShare then merges them so that a
        // hub seed cannot use the whole budget.
        var perSeed = await db.Database.SqlQuery<SeedEdgeRow>(
            $"""
             WITH RECURSIVE reach(seed, node_id, depth, via_edge) AS (
                 SELECT s, s, 0, NULL::uuid FROM unnest({seedArray}) AS s
               UNION
                 SELECT r.seed, CASE WHEN e.source_id = r.node_id THEN e.target_id ELSE e.source_id END, r.depth + 1, e.id
                 FROM reach r
                 JOIN kg_edge e ON e.source_id = r.node_id OR e.target_id = r.node_id
                 WHERE r.depth < {depth} AND e.id IS DISTINCT FROM r.via_edge
             ),
             per_seed AS (
                 SELECT seed, via_edge, min(depth) AS depth FROM reach WHERE via_edge IS NOT NULL GROUP BY seed, via_edge
             ),
             ranked AS (
                 SELECT seed, via_edge, depth, row_number() OVER (PARTITION BY seed ORDER BY depth, via_edge) AS rn FROM per_seed
             )
             SELECT seed AS "Seed", via_edge AS "EdgeId", depth AS "Depth", rn::int AS "Rank" FROM ranked WHERE rn <= {maxEdges}
             """).ToListAsync(ct);
        var reached = GraphRanking.FairShare(perSeed.Select(r => new SeedEdge(r.Seed, r.EdgeId, r.Depth, r.Rank)), maxEdges)
            .Select(r => new EdgeDepthRow(r.EdgeId, r.Depth)).ToList();

        if (reached.Count == 0)
        {
            var only = await NodesAsync(seedArray, ct);
            return new SubgraphDto(only.Select(n => new GraphNodeDto(n.Id, n.Type, n.Name, 0)).ToList(), [], seeds);
        }

        var edgeIds = reached.Select(r => r.EdgeId).ToArray();
        var edgeRows = await db.Database.SqlQuery<EdgeRow>(
            $"SELECT e.id AS \"Id\", e.source_id AS \"SourceId\", e.target_id AS \"TargetId\", e.type AS \"Type\", e.properties::text AS \"Props\" FROM kg_edge e WHERE e.id = ANY({edgeIds})").ToListAsync(ct);
        var evidence = (await db.Database.SqlQuery<EvidenceRow>(
                $"SELECT v.edge_id AS \"EdgeId\", v.chunk_id AS \"ChunkId\", v.source_url AS \"SourceUrl\", v.span AS \"Span\" FROM kg_evidence v WHERE v.edge_id = ANY({edgeIds}) ORDER BY v.source_url")
            .ToListAsync(ct)).ToLookup(v => v.EdgeId);
        var depthOf = reached.ToDictionary(r => r.EdgeId, r => r.Depth);
        var position = reached.Select((r, i) => (r.EdgeId, i)).ToDictionary(x => x.EdgeId, x => x.i);

        var nodeDepth = seeds.ToDictionary(s => s, _ => 0);
        foreach (var e in edgeRows.OrderBy(e => depthOf[e.Id]))
        {
            nodeDepth.TryAdd(e.SourceId, depthOf[e.Id]);
            nodeDepth.TryAdd(e.TargetId, depthOf[e.Id]);
        }

        var nodes = await NodesAsync(nodeDepth.Keys.ToArray(), ct);
        return new SubgraphDto(
            nodes.Select(n => new GraphNodeDto(n.Id, n.Type, n.Name, nodeDepth[n.Id])).OrderBy(n => n.Depth).ThenBy(n => n.Name, StringComparer.Ordinal).ToList(),
            edgeRows.OrderBy(e => position[e.Id]).Select(e => new GraphEdgeDto(
                e.Id, e.SourceId, e.TargetId, e.Type, e.Props, depthOf[e.Id],
                evidence[e.Id].Select(v => new GraphEvidenceDto(v.ChunkId, v.SourceUrl, v.Span)).ToList())).ToList(),
            seeds);
    }

    private async Task<List<NodeInfoRow>> NodesAsync(Guid[] ids, CancellationToken ct) =>
        await db.Database.SqlQuery<NodeInfoRow>($"SELECT n.id AS \"Id\", n.type AS \"Type\", n.name AS \"Name\" FROM kg_node n WHERE n.id = ANY({ids})").ToListAsync(ct);

    private sealed record CandidateRow(string Key, string Name);

    public async Task<IReadOnlyList<GraphNodeCandidate>> FindMergeCandidatesAsync(string type, string key, int take, CancellationToken ct)
    {
        var word = key.Split(' ', StringSplitOptions.RemoveEmptyEntries).OrderByDescending(w => w.Length).FirstOrDefault();
        if (word is null)
        {
            return [];
        }

        var pattern = "%" + word.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        return (await db.Database.SqlQuery<CandidateRow>(
            $"""
             SELECT n.key AS "Key", n.name AS "Name" FROM kg_node n
             WHERE n.type = {type} AND (n.key = {key} OR n.key LIKE {pattern})
             ORDER BY (n.key = {key}) DESC, length(n.key) LIMIT {take}
             """).ToListAsync(ct)).Select(r => new GraphNodeCandidate(r.Key, r.Name)).ToList();
    }

    private sealed record EmbedRow(Guid Id, string Type, string Name);

    public async Task<IReadOnlyList<GraphNodeToEmbed>> GetNodesWithoutEmbeddingAsync(int take, CancellationToken ct) =>
        (await db.Database.SqlQuery<EmbedRow>(
            $"SELECT n.id AS \"Id\", n.type AS \"Type\", n.name AS \"Name\" FROM kg_node n WHERE n.embedding IS NULL ORDER BY n.created_at LIMIT {take}").ToListAsync(ct))
        .Select(r => new GraphNodeToEmbed(r.Id, r.Type, r.Name)).ToList();

    public async Task SetNodeEmbeddingsAsync(IReadOnlyList<(Guid NodeId, float[] Vector)> embeddings, CancellationToken ct)
    {
        foreach (var (id, vector) in embeddings)
        {
            var v = new Pgvector.Vector(vector);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE kg_node SET embedding = {v} WHERE id = {id}", ct);
        }
    }

    public async Task<IReadOnlyList<GraphNodeHit>> LinkByVectorAsync(float[] vector, double maxDistance, int take, CancellationToken ct)
    {
        var v = new Pgvector.Vector(vector);
        return (await db.Database.SqlQuery<HitRow>(
            $"""
             SELECT n.id AS "Id", n.type AS "Type", n.name AS "Name",
                    (SELECT count(*) FROM kg_edge e WHERE e.source_id = n.id OR e.target_id = n.id)::int AS "Degree"
             FROM kg_node n
             WHERE n.embedding IS NOT NULL AND n.embedding <=> {v} <= {maxDistance}
             ORDER BY n.embedding <=> {v}
             LIMIT {take}
             """).ToListAsync(ct)).Select(r => new GraphNodeHit(r.Id, r.Type, r.Name, r.Degree)).ToList();
    }

    public async Task<IReadOnlyList<GraphNodeHit>> SearchNodesAsync(string text, string? type, int take, CancellationToken ct)
    {
        var normalized = EntityResolver.NormalizeText(text);
        if (normalized.Length == 0)
        {
            return [];
        }

        var pattern = $"%{normalized}%";
        return (await db.Database.SqlQuery<HitRow>(
            $"""
             SELECT n.id AS "Id", n.type AS "Type", n.name AS "Name",
                    (SELECT count(*) FROM kg_edge e WHERE e.source_id = n.id OR e.target_id = n.id)::int AS "Degree"
             FROM kg_node n
             WHERE n.id IN (SELECT a.node_id FROM kg_alias a WHERE a.normalized LIKE {pattern})
               AND ({type}::text IS NULL OR n.type = {type})
             ORDER BY "Degree" DESC, n.name
             LIMIT {take}
             """).ToListAsync(ct)).Select(r => new GraphNodeHit(r.Id, r.Type, r.Name, r.Degree)).ToList();
    }

    public async Task<GraphStats> GetStatsAsync(CancellationToken ct)
    {
        async Task<long> Total(FormattableString sql) => (await db.Database.SqlQuery<TotalRow>(sql).ToListAsync(ct)).Single().Value;
        var nodesByType = (await db.Database.SqlQuery<CountRow>($"SELECT type AS \"Key\", count(*) AS \"Count\" FROM kg_node GROUP BY type").ToListAsync(ct)).ToDictionary(r => r.Key, r => r.Count);
        var edgesByType = (await db.Database.SqlQuery<CountRow>($"SELECT type AS \"Key\", count(*) AS \"Count\" FROM kg_edge GROUP BY type").ToListAsync(ct)).ToDictionary(r => r.Key, r => r.Count);
        return new GraphStats(
            await Total($"SELECT count(*) AS \"Value\" FROM kg_node"),
            await Total($"SELECT count(*) AS \"Value\" FROM kg_edge"),
            await Total($"SELECT count(*) AS \"Value\" FROM kg_evidence"),
            nodesByType, edgesByType,
            await Total($"SELECT count(*) AS \"Value\" FROM kg_merge_log"));
    }

    public async Task<IReadOnlyList<GraphMergeSample>> SampleMergesAsync(int take, CancellationToken ct) =>
        (await db.Database.SqlQuery<MergeRow>(
            $"""
             SELECT n.type AS "Type", n.name AS "Node", m.merged_name AS "Merged", m.rule AS "Rule"
             FROM kg_merge_log m JOIN kg_node n ON n.id = m.node_id
             ORDER BY random() LIMIT {take}
             """).ToListAsync(ct)).Select(r => new GraphMergeSample(r.Type, r.Node, r.Merged, r.Rule)).ToList();
}
