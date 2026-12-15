namespace Scraper.Application.Features.Graph;

/// <summary>An edge reached from one seed: its depth and its position among that seed's own edges (1 = nearest).</summary>
public sealed record SeedEdge(Guid Seed, Guid EdgeId, int Depth, int RankInSeed);

/// <summary>
/// Picks the facts that fit the answer budget when several seeds were linked. Taking edges by depth alone lets a hub seed
/// (a skill, level or city with hundreds of edges) use the whole budget and push out the edges of the specific seeds; here
/// every seed gets an equal share instead: the nearest edge of each seed first, then the second nearest of each, and so on.
/// An edge reached from several seeds is kept once, at its best position.
/// </summary>
public static class GraphRanking
{
    public static IReadOnlyList<(Guid EdgeId, int Depth)> FairShare(IEnumerable<SeedEdge> reached, int maxEdges)
    {
        var best = new Dictionary<Guid, (int Rank, int Depth)>();
        foreach (var r in reached)
        {
            if (!best.TryGetValue(r.EdgeId, out var current) || (r.RankInSeed, r.Depth).CompareTo(current) < 0)
            {
                best[r.EdgeId] = (r.RankInSeed, r.Depth);
            }
        }

        var depthOf = reached.GroupBy(r => r.EdgeId).ToDictionary(g => g.Key, g => g.Min(r => r.Depth));
        return best
            .OrderBy(kv => kv.Value.Rank)
            .ThenBy(kv => depthOf[kv.Key])
            .ThenBy(kv => kv.Key)
            .Take(Math.Max(maxEdges, 0))
            .Select(kv => (kv.Key, depthOf[kv.Key]))
            .ToList();
    }
}
