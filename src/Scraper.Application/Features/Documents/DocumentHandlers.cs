using FluentValidation;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Domain.Common;
using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Documents;

public sealed record ListDocumentsQuery(string? Site, PageStatus? Status, string? UrlContains, int Page, int PageSize)
    : IQuery<PagedResult<DocumentListItemDto>>;

public sealed class ListDocumentsHandler(IDocumentReadRepository documents)
    : IQueryHandler<ListDocumentsQuery, PagedResult<DocumentListItemDto>>
{
    public async Task<Result<PagedResult<DocumentListItemDto>>> Handle(ListDocumentsQuery r, CancellationToken ct) =>
        await documents.ListAsync(r.Site, r.Status, r.UrlContains, Math.Max(1, r.Page), Math.Clamp(r.PageSize, 1, 100), ct);
}

public sealed record GetDocumentQuery(Guid Id) : IQuery<DocumentDto>;

public sealed class GetDocumentHandler(IDocumentReadRepository documents) : IQueryHandler<GetDocumentQuery, DocumentDto>
{
    public async Task<Result<DocumentDto>> Handle(GetDocumentQuery r, CancellationToken ct) =>
        await documents.GetAsync(r.Id, ct) is { } doc ? doc : Errors.Documents.NotFound;
}

public sealed record GetDocumentVersionsQuery(Guid Id) : IQuery<IReadOnlyList<DocumentVersionSummaryDto>>;

public sealed class GetDocumentVersionsHandler(IDocumentReadRepository documents)
    : IQueryHandler<GetDocumentVersionsQuery, IReadOnlyList<DocumentVersionSummaryDto>>
{
    public async Task<Result<IReadOnlyList<DocumentVersionSummaryDto>>> Handle(GetDocumentVersionsQuery r, CancellationToken ct) =>
        await documents.GetVersionsAsync(r.Id, ct) is { } versions
            ? Result.Success(versions)
            : Errors.Documents.NotFound;
}

public sealed record GetDocumentVersionQuery(Guid Id, int VersionNo) : IQuery<DocumentVersionDto>;

public sealed class GetDocumentVersionHandler(IDocumentReadRepository documents) : IQueryHandler<GetDocumentVersionQuery, DocumentVersionDto>
{
    public async Task<Result<DocumentVersionDto>> Handle(GetDocumentVersionQuery r, CancellationToken ct) =>
        await documents.GetVersionAsync(r.Id, r.VersionNo, ct) is { } version ? version : Errors.Documents.VersionNotFound;
}

public sealed record GetDocumentLinksQuery(Guid Id) : IQuery<DocumentLinksDto>;

public sealed class GetDocumentLinksHandler(IDocumentReadRepository documents) : IQueryHandler<GetDocumentLinksQuery, DocumentLinksDto>
{
    public async Task<Result<DocumentLinksDto>> Handle(GetDocumentLinksQuery r, CancellationToken ct) =>
        await documents.GetLinksAsync(r.Id, ct) is { } links ? links : Errors.Documents.NotFound;
}

public sealed record GetRawPageQuery(Guid PageId) : IQuery<RawPageDto>;

public sealed class GetRawPageHandler(IRawPageRepository rawPages) : IQueryHandler<GetRawPageQuery, RawPageDto>
{
    public async Task<Result<RawPageDto>> Handle(GetRawPageQuery r, CancellationToken ct)
    {
        var raw = await rawPages.GetLatestForPageAsync(r.PageId, ct);
        return raw is null
            ? Errors.Documents.RawNotFound
            : new RawPageDto(
                r.PageId, raw.CrawlId, raw.Url, raw.StatusCode, raw.ContentType, raw.ETag, raw.LastModifiedHeader,
                raw.FetchedAt, raw.FetchDurationMs, raw.Html);
    }
}

public sealed record SearchDocumentsQuery(string Query, string? Site, int Page, int PageSize) : IQuery<PagedResult<SearchHitDto>>;

public sealed class SearchDocumentsValidator : AbstractValidator<SearchDocumentsQuery>
{
    public SearchDocumentsValidator()
    {
        RuleFor(q => q.Query).NotEmpty().MaximumLength(200);
    }
}

public sealed class SearchDocumentsHandler(IDocumentReadRepository documents) : IQueryHandler<SearchDocumentsQuery, PagedResult<SearchHitDto>>
{
    public async Task<Result<PagedResult<SearchHitDto>>> Handle(SearchDocumentsQuery r, CancellationToken ct) =>
        await documents.SearchAsync(r.Query.Trim(), r.Site, Math.Max(1, r.Page), Math.Clamp(r.PageSize, 1, 50), ct);
}

/// <summary>Streams every document with all its versions (the sample data export).</summary>
public sealed record ExportDocumentsQuery(string? Site) : IQuery<IAsyncEnumerable<DocumentExportDto>>;

public sealed class ExportDocumentsHandler(IDocumentReadRepository documents)
    : IQueryHandler<ExportDocumentsQuery, IAsyncEnumerable<DocumentExportDto>>
{
    public Task<Result<IAsyncEnumerable<DocumentExportDto>>> Handle(ExportDocumentsQuery r, CancellationToken ct) =>
        Task.FromResult(Result.Success(documents.ExportAsync(r.Site, ct)));
}
