using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scraper.Api.Common;
using Scraper.Application.Features.System;
using Scraper.Domain.Enums;

namespace Scraper.Api.Controllers;

[ApiController]
[Route("api/v1")]
public sealed class SystemController(ISender sender) : ControllerBase
{
    /// <summary>Public: dependency status, queue length and the workers that are alive.</summary>
    [HttpGet("health")]
    [AllowAnonymous]
    public async Task<IActionResult> Health(CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new GetHealthQuery(), ct));

    /// <summary>Failed jobs parked in the dead-letter queue, with their last error and attempt count. Admin only.</summary>
    [HttpGet("dlq")]
    [Authorize(Policy = Policies.Admin)]
    public async Task<IActionResult> DeadLetters(
        [FromQuery] DeadLetterStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new ListDeadLettersQuery(status, page, pageSize), ct));

    /// <summary>Put a dead-lettered URL back on the queue with a fresh attempt counter. Admin only.</summary>
    [HttpPost("dlq/{id:guid}/retry")]
    [Authorize(Policy = Policies.Admin)]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new RetryDeadLetterCommand(id), ct), "Job re-queued");
}
