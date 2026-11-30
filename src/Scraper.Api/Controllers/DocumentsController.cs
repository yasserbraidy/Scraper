using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scraper.Api.Common;
using Scraper.Application.Features.Documents;
using Scraper.Domain.Enums;

namespace Scraper.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize(Policy = Policies.Viewer)]
public sealed class DocumentsController(ISender sender) : ControllerBase
{
    /// <summary>Cleaned documents (current version of each page), filterable and paginated.</summary>
    [HttpGet("documents")]
    public async Task<IActionResult> List(
        [FromQuery] string? site, [FromQuery] PageStatus? status, [FromQuery] string? q,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new ListDocumentsQuery(site, status, q, page, pageSize), ct));

    [HttpGet("documents/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new GetDocumentQuery(id), ct));

    /// <summary>Version history of a document, newest first.</summary>
    [HttpGet("documents/{id:guid}/versions")]
    public async Task<IActionResult> Versions(Guid id, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new GetDocumentVersionsQuery(id), ct));

    /// <summary>One specific version, with its content.</summary>
    [HttpGet("documents/{id:guid}/versions/{versionNo:int}")]
    public async Task<IActionResult> Version(Guid id, int versionNo, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new GetDocumentVersionQuery(id, versionNo), ct));

    /// <summary>Links the document contains, and the documents that link to it.</summary>
    [HttpGet("documents/{id:guid}/links")]
    public async Task<IActionResult> Links(Guid id, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new GetDocumentLinksQuery(id), ct));

    /// <summary>The raw HTML and fetch details (status code, fetch time, validators) of a page.</summary>
    [HttpGet("pages/{id:guid}/raw")]
    public async Task<IActionResult> Raw(Guid id, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new GetRawPageQuery(id), ct));

    /// <summary>
    /// Full-text keyword search (PostgreSQL tsvector + GIN index, ranked) with highlighted snippets.
    /// Snippets are HTML-escaped; matches are wrapped in &lt;mark&gt;.
    /// </summary>
    [HttpGet("search")]
    public async Task<IActionResult> Search(
        [FromQuery] string q, [FromQuery] string? site, [FromQuery] int page = 1, [FromQuery] int pageSize = 10, CancellationToken ct = default) =>
        this.ToActionResult(await sender.Send(new SearchDocumentsQuery(q ?? string.Empty, site, page, pageSize), ct));

    /// <summary>Sample data export as NDJSON: every document with all its versions. Admin only.</summary>
    [HttpGet("export/documents")]
    [Authorize(Policy = Policies.Admin)]
    public async Task Export([FromQuery] string? site, CancellationToken ct)
    {
        var result = await sender.Send(new ExportDocumentsQuery(site), ct);
        Response.ContentType = "application/x-ndjson";
        Response.Headers.ContentDisposition = $"attachment; filename=\"documents{(site is null ? string.Empty : "-" + site)}.ndjson\"";

        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
        };
        await foreach (var document in result.Value.WithCancellation(ct))
        {
            await JsonSerializer.SerializeAsync(Response.Body, document, options, ct);
            await Response.WriteAsync("\n", ct);
        }
    }
}
