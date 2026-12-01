using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scraper.Api.Common;
using Scraper.Application.Features.Tracking;
using Scraper.Domain.Enums;

namespace Scraper.Api.Controllers;

/// <summary>Monitoring endpoints: throughput, the job tracker, the activity timeline and document changes (viewer and up).</summary>
[ApiController]
[Route("api/v1")]
[Authorize(Policy = Policies.Viewer)]
public sealed class TrackingController(ISender sender) : ControllerBase
{
    /// <summary>Finished jobs per time bucket over a recent window (live throughput chart).</summary>
    [HttpGet("metrics/throughput")]
    public async Task<IActionResult> Throughput([FromQuery] int minutes = 30, [FromQuery] int bucketSeconds = 60, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new GetThroughputQuery(minutes, bucketSeconds), ct));

    /// <summary>Every crawl job (one URL in one crawl) with status, attempts, HTTP code and error; filterable and paginated.</summary>
    [HttpGet("jobs")]
    public async Task<IActionResult> Jobs(
        [FromQuery] Guid? crawlId, [FromQuery] string? site, [FromQuery] CrawlUrlStatus? status, [FromQuery] string? q,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new ListJobsQuery(crawlId, site, status, q, page, pageSize), ct));

    /// <summary>Recent events across crawls, jobs and documents, newest first. <c>types</c> is a comma list such as "job,page.changed".</summary>
    [HttpGet("activity")]
    public async Task<IActionResult> Activity([FromQuery] int take = 50, [FromQuery] string? types = null, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(
            new GetActivityQuery(take, types?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)), ct));

    /// <summary>New, changed or removed documents, newest first.</summary>
    [HttpGet("changes")]
    public async Task<IActionResult> Changes(
        [FromQuery] string? site, [FromQuery] ChangeKind kind = ChangeKind.Changed, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new ListChangesQuery(site, kind, page, pageSize), ct));

    /// <summary>Block-level and field-level diff between two versions of a document (defaults to previous vs current).</summary>
    [HttpGet("documents/{id:guid}/diff")]
    public async Task<IActionResult> Diff(Guid id, [FromQuery] int? from, [FromQuery] int? to, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new GetDocumentDiffQuery(id, from, to), ct));
}
