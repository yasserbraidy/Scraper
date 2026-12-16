using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scraper.Api.Common;
using Scraper.Application.Features.Ai;
using Scraper.Application.Features.Ask;
using Scraper.Application.Features.Search;

namespace Scraper.Api.Controllers;

public sealed record AskRequest(string Question, string? Mode, string? Site, int? Depth = null);
public sealed record JudgeRequest(string Question, string Expected, string Actual);
public sealed record GroundedRequest(string Answer, string[] Snippets);

/// <summary>Hybrid retrieval, cited answers and the model-cost report (Phase 2).</summary>
[ApiController]
[Route("api/v1")]
[Authorize(Policy = Policies.Viewer)]
public sealed class AskController(ISender sender) : ControllerBase
{
    /// <summary>Keyword (tsvector) plus vector (pgvector) search over the current chunks, fused with reciprocal rank fusion. Scores of both methods are returned.</summary>
    [HttpGet("search/hybrid")]
    public async Task<IActionResult> Hybrid([FromQuery] string q, [FromQuery] string? site, [FromQuery] int limit = 10, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new HybridSearchQuery(q ?? string.Empty, site, limit), ct));

    /// <summary>
    /// Answers a question only from the retrieved chunks. Every sentence cites a source URL with a snippet; citations to chunks
    /// that were not retrieved are removed; when the sources do not contain the answer, <c>answered</c> is false.
    /// </summary>
    [HttpPost("ask")]
    public async Task<IActionResult> Ask([FromBody] AskRequest request, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new AskCommand(request.Question ?? string.Empty, request.Mode ?? "rag", request.Site, request.Depth), ct));

    /// <summary>Grades an answer against an expected one with the judge model (used by the evaluation script). Admin only.</summary>
    [HttpPost("eval/judge")]
    [Authorize(Policy = Policies.Admin)]
    public async Task<IActionResult> Judge([FromBody] JudgeRequest request, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new JudgeAnswerCommand(request.Question ?? string.Empty, request.Expected ?? string.Empty, request.Actual ?? string.Empty), ct));

    /// <summary>Checks that every claim of an answer is stated by the snippets it cites (groundedness). Admin only.</summary>
    [HttpPost("eval/grounded")]
    [Authorize(Policy = Policies.Admin)]
    public async Task<IActionResult> Grounded([FromBody] GroundedRequest request, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new CheckGroundednessCommand(request.Answer ?? string.Empty, request.Snippets ?? []), ct));

    /// <summary>Queues re-indexing of every current page version (optionally one site). Returns how many were queued; the work happens on the workers.</summary>
    [HttpPost("ai/reindex")]
    [Authorize(Policy = Policies.Admin)]
    public async Task<IActionResult> Reindex([FromQuery] string? site, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new ReindexCommand(site), ct));

    /// <summary>The current chunks of a page: their ids are the evidence ids of gold answers.</summary>
    [HttpGet("chunks")]
    public async Task<IActionResult> Chunks([FromQuery] string url, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new GetChunksByUrlQuery(url ?? string.Empty), ct));

    /// <summary>What indexing, answering and judging cost: totals, real versus cache-served, by purpose, model and day.</summary>
    [HttpGet("ai/usage")]
    public async Task<IActionResult> Usage([FromQuery] int days = 30, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new GetAiUsageQuery(days), ct));

    /// <summary>A 2D map of the embedded chunks (PCA of their vectors), optionally one site: the shape of the data retrieval searches.</summary>
    [HttpGet("ai/map")]
    public async Task<IActionResult> Map([FromQuery] string? site, [FromQuery] int take = 500, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new GetEmbeddingMapQuery(site, take), ct));

    /// <summary>One chunk with its text and embedding.</summary>
    [HttpGet("ai/chunks/{id:guid}")]
    public async Task<IActionResult> ChunkDetail(Guid id, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new GetChunkDetailQuery(id), ct));
}
