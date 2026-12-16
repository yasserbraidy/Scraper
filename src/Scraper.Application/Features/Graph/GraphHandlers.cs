using FluentValidation;
using Scraper.Application.Abstractions;
using Scraper.Domain.Common;

namespace Scraper.Application.Features.Graph;

public sealed record SearchGraphQuery(string Text, string? Type, int Take) : IQuery<IReadOnlyList<GraphNodeHit>>;

public sealed class SearchGraphValidator : AbstractValidator<SearchGraphQuery>
{
    public SearchGraphValidator()
    {
        RuleFor(q => q.Text).NotEmpty().MaximumLength(200);
        RuleFor(q => q.Take).InclusiveBetween(1, 100);
        RuleFor(q => q.Type).Must(t => t is null || Domain.Graph.Ontology.IsNodeType(t)).WithMessage("Unknown node type.");
    }
}

public sealed class SearchGraphHandler(IGraphRepository graph) : IQueryHandler<SearchGraphQuery, IReadOnlyList<GraphNodeHit>>
{
    public async Task<Result<IReadOnlyList<GraphNodeHit>>> Handle(SearchGraphQuery request, CancellationToken ct) =>
        Result<IReadOnlyList<GraphNodeHit>>.Success(await SearchWithTypoFallbackAsync(request, ct));

    private async Task<IReadOnlyList<GraphNodeHit>> SearchWithTypoFallbackAsync(SearchGraphQuery request, CancellationToken ct)
    {
        var hits = await graph.SearchNodesAsync(request.Text, request.Type, request.Take, ct);
        if (hits.Count > 0)
        {
            return hits;
        }

        // Nothing contains the text: try names a couple of edits away (a typo), then honour the type filter.
        var fuzzy = await graph.LinkFuzzyAsync(Domain.Graph.EntityResolver.NormalizeText(request.Text), request.Take, ct);
        return request.Type is null ? fuzzy : fuzzy.Where(h => h.Type == request.Type).ToList();
    }
}

/// <summary>The neighbourhood of one node up to <paramref name="Depth"/> hops, with the evidence of every edge.</summary>
public sealed record GetNeighborsQuery(Guid NodeId, int Depth) : IQuery<SubgraphDto>;

public sealed class GetNeighborsValidator : AbstractValidator<GetNeighborsQuery>
{
    public GetNeighborsValidator() => RuleFor(q => q.Depth).InclusiveBetween(1, GraphLimits.MaxDepth);
}

public sealed class GetNeighborsHandler(IGraphRepository graph) : IQueryHandler<GetNeighborsQuery, SubgraphDto>
{
    public async Task<Result<SubgraphDto>> Handle(GetNeighborsQuery request, CancellationToken ct)
    {
        var sub = await graph.TraverseAsync([request.NodeId], request.Depth, GraphLimits.MaxEdges, ct);
        return sub.Nodes.Count == 0 ? Error.NotFound("graph.node_not_found", "No such node.") : sub;
    }
}

public sealed record GetGraphStatsQuery : IQuery<GraphStats>;

public sealed class GetGraphStatsHandler(IGraphRepository graph) : IQueryHandler<GetGraphStatsQuery, GraphStats>
{
    public async Task<Result<GraphStats>> Handle(GetGraphStatsQuery request, CancellationToken ct) => await graph.GetStatsAsync(ct);
}

/// <summary>A random sample of entity-resolution merges, for the hand check of their quality.</summary>
public sealed record SampleMergesQuery(int Take) : IQuery<IReadOnlyList<GraphMergeSample>>;

public sealed class SampleMergesValidator : AbstractValidator<SampleMergesQuery>
{
    public SampleMergesValidator() => RuleFor(q => q.Take).InclusiveBetween(1, 200);
}

public sealed class SampleMergesHandler(IGraphRepository graph) : IQueryHandler<SampleMergesQuery, IReadOnlyList<GraphMergeSample>>
{
    public async Task<Result<IReadOnlyList<GraphMergeSample>>> Handle(SampleMergesQuery request, CancellationToken ct) =>
        Result<IReadOnlyList<GraphMergeSample>>.Success(await graph.SampleMergesAsync(request.Take, ct));
}

public static class GraphLimits
{
    public const int MaxDepth = 4;
    public const int MaxEdges = 300;
}
