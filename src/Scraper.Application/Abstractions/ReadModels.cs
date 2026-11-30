using Scraper.Application.Features.Documents;
using Scraper.Domain.Enums;

namespace Scraper.Application.Abstractions;

/// <summary>Read side for documents: projections straight to DTOs, never tracked entities.</summary>
public interface IDocumentReadRepository
{
    Task<PagedResult<DocumentListItemDto>> ListAsync(string? site, PageStatus? status, string? urlContains, int page, int pageSize, CancellationToken ct);
    Task<DocumentDto?> GetAsync(Guid pageId, CancellationToken ct);
    Task<IReadOnlyList<DocumentVersionSummaryDto>?> GetVersionsAsync(Guid pageId, CancellationToken ct);
    Task<DocumentVersionDto?> GetVersionAsync(Guid pageId, int versionNo, CancellationToken ct);
    Task<DocumentLinksDto?> GetLinksAsync(Guid pageId, CancellationToken ct);
    Task<PagedResult<SearchHitDto>> SearchAsync(string query, string? site, int page, int pageSize, CancellationToken ct);

    /// <summary>All versions of all documents of a site, for the sample data export.</summary>
    IAsyncEnumerable<DocumentExportDto> ExportAsync(string? site, CancellationToken ct);
}
