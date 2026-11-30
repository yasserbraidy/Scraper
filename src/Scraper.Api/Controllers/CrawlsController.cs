using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scraper.Api.Common;
using Scraper.Application.Features.Crawls;
using Scraper.Domain.Enums;

namespace Scraper.Api.Controllers;

public sealed record StartCrawlRequest(string Site, CrawlMode Mode = CrawlMode.Full, int? MaxPages = null, int? MaxDepth = null);

[ApiController]
[Route("api/v1")]
public sealed class CrawlsController(ISender sender) : ControllerBase
{
    /// <summary>The configured sites a crawl can be started for.</summary>
    [HttpGet("sites")]
    [Authorize(Policy = Policies.Viewer)]
    public async Task<IActionResult> Sites(CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new ListSitesQuery(), ct));

    /// <summary>Start a crawl (full, or incremental: only changed pages produce new versions). Admin only.</summary>
    [HttpPost("crawls")]
    [Authorize(Policy = Policies.Admin)]
    public async Task<IActionResult> Start([FromBody] StartCrawlRequest request, CancellationToken ct) =>
        this.ToActionResult(
            await sender.Send(new StartCrawlCommand(request.Site, request.Mode, request.MaxPages, request.MaxDepth, User.GetUserId()), ct),
            "Crawl started");

    /// <summary>List crawls, newest first, each with its progress counters.</summary>
    [HttpGet("crawls")]
    [Authorize(Policy = Policies.Viewer)]
    public async Task<IActionResult> List([FromQuery] string? site, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new ListCrawlsQuery(site, page, pageSize), ct));

    /// <summary>A crawl's progress and its errors.</summary>
    [HttpGet("crawls/{id:guid}")]
    [Authorize(Policy = Policies.Viewer)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new GetCrawlQuery(id), ct));
}
