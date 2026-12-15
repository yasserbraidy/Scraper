using System.Text;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Domain.Common;
using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Search;

/// <summary>Reciprocal rank fusion: merges ranked lists without needing their scores to be comparable.</summary>
public static class RankFusion
{
    /// <summary>The constant from the original RRF paper; it damps the influence of the very top ranks.</summary>
    public const int K = 60;

    /// <summary>score(d) = sum over lists of 1 / (K + rank(d)), ranks starting at 1. Returns ids best first (ties keep first-list order).</summary>
    public static IReadOnlyList<(Guid Id, double Score)> Fuse(params IReadOnlyList<Guid>[] rankedLists)
    {
        var scores = new Dictionary<Guid, double>();
        var firstSeen = new List<Guid>();
        foreach (var list in rankedLists)
        {
            for (var i = 0; i < list.Count; i++)
            {
                var contribution = 1.0 / (K + i + 1);
                if (scores.TryGetValue(list[i], out var current))
                {
                    scores[list[i]] = current + contribution;
                }
                else
                {
                    scores[list[i]] = contribution;
                    firstSeen.Add(list[i]);
                }
            }
        }

        return firstSeen
            .Select((id, position) => (Id: id, Score: scores[id], Position: position))
            .OrderByDescending(x => x.Score).ThenBy(x => x.Position)
            .Select(x => (x.Id, x.Score)).ToList();
    }
}

/// <summary>Turns a natural-language question into a safe OR query for <c>to_tsquery</c>: words only, so no user input reaches the query syntax.</summary>
public static class QueryTerms
{
    public static string ToOrQuery(string text)
    {
        var terms = new List<string>();
        var word = new StringBuilder();

        void End()
        {
            if (word.Length >= 2)
            {
                var t = word.ToString().ToLowerInvariant();
                if (!terms.Contains(t))
                {
                    terms.Add(t);
                }
            }

            word.Clear();
        }

        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                word.Append(c);
            }
            else
            {
                End();
            }
        }

        End();
        return string.Join(" | ", terms.Take(40));
    }
}

public sealed record HybridHit(ChunkCandidate Chunk, double Fused, int? KeywordRank, double? KeywordScore, int? VectorRank, double? VectorScore);

/// <param name="VectorUsed">False when the question could not be embedded (no key, provider down): the result is keyword-only.</param>
public sealed record HybridResult(IReadOnlyList<HybridHit> Hits, bool VectorUsed);

/// <summary>
/// Hybrid retrieval: keyword (tsvector) and vector (pgvector) search over the current chunks, fused with reciprocal rank
/// fusion, optionally filtered by site. Embedding the question is the one model call that happens on the request path
/// (it is cached by content hash and costed like every other call); if it fails the search degrades to keyword-only.
/// </summary>
public sealed class HybridSearchService(
    IChunkSearch search,
    AiGateway gateway,
    IOptions<AiOptions> options,
    ILogger<HybridSearchService> logger)
{
    private const int MinPerSite = 2;

    /// <param name="diversifySites">With no site filter, also include the best chunks of every indexed site, so a multi-source question can cite each of them.</param>
    public async Task<HybridResult> SearchAsync(string query, string? site, int limit, bool diversifySites, CancellationToken ct)
    {
        var setting = options.Value.ChunkSetting;
        float[]? vector = null;
        try
        {
            vector = (await gateway.EmbedAsync([query], AiPurpose.Ask, null, ct))[0];
        }
        catch (AiProviderException ex)
        {
            logger.LogWarning("The question could not be embedded; falling back to keyword search only: {Message}", ex.Message);
        }

        var hits = (await FuseAsync(query, vector, site, limit, setting, ct)).ToList();
        if (site is null && diversifySites)
        {
            var present = hits.Select(h => h.Chunk.SiteKey).ToHashSet();
            foreach (var other in (await search.IndexedSitesAsync(setting, ct)).Where(s => !present.Contains(s)))
            {
                hits.AddRange((await FuseAsync(query, vector, other, MinPerSite, setting, ct)).Where(h => hits.All(x => x.Chunk.ChunkId != h.Chunk.ChunkId)));
            }
        }

        return new HybridResult(hits, vector is not null);
    }

    private async Task<IReadOnlyList<HybridHit>> FuseAsync(string query, float[]? vector, string? site, int limit, string setting, CancellationToken ct)
    {
        var pool = Math.Max(30, limit * 3);
        var tsQuery = QueryTerms.ToOrQuery(query);
        var keyword = tsQuery.Length == 0 ? [] : await search.KeywordAsync(tsQuery, site, setting, pool, ct);
        var semantic = vector is null ? [] : await search.VectorAsync(vector, site, setting, pool, ct);

        var byId = keyword.Concat(semantic).GroupBy(c => c.ChunkId).ToDictionary(g => g.Key, g => g.First());
        var keywordRank = keyword.Select((c, i) => (c.ChunkId, Rank: i + 1, c.Score)).ToDictionary(x => x.ChunkId);
        var vectorRank = semantic.Select((c, i) => (c.ChunkId, Rank: i + 1, c.Score)).ToDictionary(x => x.ChunkId);

        return RankFusion.Fuse(keyword.Select(c => c.ChunkId).ToList(), semantic.Select(c => c.ChunkId).ToList())
            .Take(limit)
            .Select(f => new HybridHit(
                byId[f.Id], f.Score,
                keywordRank.TryGetValue(f.Id, out var k) ? k.Rank : null, keywordRank.TryGetValue(f.Id, out k) ? k.Score : null,
                vectorRank.TryGetValue(f.Id, out var v) ? v.Rank : null, vectorRank.TryGetValue(f.Id, out v) ? v.Score : null))
            .ToList();
    }
}

public sealed record HybridHitDto(
    Guid ChunkId, string Site, string Url, string HeadingPath, string Snippet, int VersionNo,
    double Score, int? KeywordRank, double? KeywordScore, int? VectorRank, double? VectorScore);

public sealed record HybridSearchDto(string Query, string Mode, IReadOnlyList<HybridHitDto> Hits);

public sealed record HybridSearchQuery(string Query, string? Site, int Limit) : IQuery<HybridSearchDto>;

public sealed class HybridSearchValidator : AbstractValidator<HybridSearchQuery>
{
    public HybridSearchValidator()
    {
        RuleFor(q => q.Query).NotEmpty().MaximumLength(500);
        RuleFor(q => q.Limit).InclusiveBetween(1, 50);
    }
}

public sealed class HybridSearchHandler(HybridSearchService search) : IQueryHandler<HybridSearchQuery, HybridSearchDto>
{
    public async Task<Result<HybridSearchDto>> Handle(HybridSearchQuery request, CancellationToken ct)
    {
        var result = await search.SearchAsync(request.Query.Trim(), string.IsNullOrWhiteSpace(request.Site) ? null : request.Site, request.Limit, diversifySites: false, ct);
        return new HybridSearchDto(
            request.Query.Trim(),
            result.VectorUsed ? "hybrid" : "keyword-only",
            result.Hits.Select(h => new HybridHitDto(
                h.Chunk.ChunkId, h.Chunk.SiteKey, h.Chunk.Url, h.Chunk.HeadingPath, Snippet.Make(h.Chunk.Text), h.Chunk.VersionNo,
                h.Fused, h.KeywordRank, h.KeywordScore, h.VectorRank, h.VectorScore)).ToList());
    }
}

/// <summary>Short display text of a chunk.</summary>
public static class Snippet
{
    public static string Make(string text, int max = 240)
    {
        var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length <= max ? flat : flat[..max].TrimEnd() + "…";
    }
}
