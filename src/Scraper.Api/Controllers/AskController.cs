using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scraper.Api.Common;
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

    /// <summary>What indexing, answering and judging cost: totals, real versus cache-served, by purpose, model and day.</summary>
    [HttpGet("ai/usage")]
    public async Task<IActionResult> Usage([FromQuery] int days = 30, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new GetAiUsageQuery(days), ct));
}
