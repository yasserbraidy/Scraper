using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scraper.Api.Common;
using Scraper.Application.Features.Graph;

namespace Scraper.Api.Controllers;

/// <summary>Read access to the knowledge graph (Track 1): node search, neighbourhoods with evidence, statistics.</summary>
[ApiController]
[Route("api/v1/graph")]
[Authorize(Policy = Policies.Viewer)]
public sealed class GraphController(ISender sender) : ControllerBase
{
    /// <summary>Finds nodes by name (matches every spelling seen), most connected first.</summary>
    [HttpGet("search")]
    public async Task<IActionResult> Search([FromQuery] string q, [FromQuery] string? type, [FromQuery] int take = 20, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new SearchGraphQuery(q ?? string.Empty, type, take), ct));

    /// <summary>The subgraph within <c>depth</c> hops of a node (recursive query), with the source URL and span of every edge.</summary>
    [HttpGet("nodes/{id:guid}/neighbors")]
    public async Task<IActionResult> Neighbors(Guid id, [FromQuery] int depth = 1, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new GetNeighborsQuery(id, depth), ct));

    [HttpGet("stats")]
    public async Task<IActionResult> Stats(CancellationToken ct) => this.ToActionResult(await sender.Send(new GetGraphStatsQuery(), ct));

    /// <summary>A random sample of entity-resolution merges (original spelling, node, rule) for the hand check.</summary>
    [HttpGet("merges")]
    [Authorize(Policy = Policies.Admin)]
    public async Task<IActionResult> Merges([FromQuery] int take = 20, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new SampleMergesQuery(take), ct));
}
