using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Domain.Common;
using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Tracking;

public sealed record GetThroughputQuery(int WindowMinutes, int BucketSeconds) : IQuery<ThroughputDto>;

public sealed class GetThroughputHandler(ITrackingReadRepository tracking, TimeProvider clock) : IQueryHandler<GetThroughputQuery, ThroughputDto>
{
    public async Task<Result<ThroughputDto>> Handle(GetThroughputQuery r, CancellationToken ct) =>
        await tracking.GetThroughputAsync(Math.Clamp(r.WindowMinutes, 1, 240), Math.Clamp(r.BucketSeconds, 10, 600), clock.GetUtcNow(), ct);
}

public sealed record ListJobsQuery(Guid? CrawlId, string? Site, CrawlUrlStatus? Status, string? UrlContains, int Page, int PageSize)
    : IQuery<PagedResult<JobDto>>;

public sealed class ListJobsHandler(ITrackingReadRepository tracking) : IQueryHandler<ListJobsQuery, PagedResult<JobDto>>
{
    public async Task<Result<PagedResult<JobDto>>> Handle(ListJobsQuery r, CancellationToken ct) =>
        await tracking.ListJobsAsync(r.CrawlId, r.Site, r.Status, r.UrlContains, Math.Max(1, r.Page), Math.Clamp(r.PageSize, 1, 100), ct);
}

public sealed record GetActivityQuery(int Take, IReadOnlyCollection<string>? Types) : IQuery<IReadOnlyList<ActivityEventDto>>;

public sealed class GetActivityHandler(ITrackingReadRepository tracking) : IQueryHandler<GetActivityQuery, IReadOnlyList<ActivityEventDto>>
{
    public async Task<Result<IReadOnlyList<ActivityEventDto>>> Handle(GetActivityQuery r, CancellationToken ct) =>
        Result.Success(await tracking.GetActivityAsync(Math.Clamp(r.Take, 1, 200), r.Types, ct));
}

public sealed record ListChangesQuery(string? Site, ChangeKind Kind, int Page, int PageSize) : IQuery<PagedResult<ChangeDto>>;

public sealed class ListChangesHandler(ITrackingReadRepository tracking) : IQueryHandler<ListChangesQuery, PagedResult<ChangeDto>>
{
    public async Task<Result<PagedResult<ChangeDto>>> Handle(ListChangesQuery r, CancellationToken ct) =>
        await tracking.ListChangesAsync(r.Site, r.Kind, Math.Max(1, r.Page), Math.Clamp(r.PageSize, 1, 100), ct);
}

/// <summary>Diff of two versions of a document. <c>From</c>/<c>To</c> default to the previous and the current version.</summary>
public sealed record GetDocumentDiffQuery(Guid Id, int? From, int? To) : IQuery<DocumentDiffDto>;

public sealed class GetDocumentDiffHandler(IDocumentReadRepository documents) : IQueryHandler<GetDocumentDiffQuery, DocumentDiffDto>
{
    public async Task<Result<DocumentDiffDto>> Handle(GetDocumentDiffQuery r, CancellationToken ct)
    {
        var versions = await documents.GetVersionsAsync(r.Id, ct);
        if (versions is null)
        {
            return Errors.Documents.NotFound;
        }

        var ordered = versions.Select(v => v.VersionNo).Order().ToList();
        var to = r.To ?? ordered[^1];
        var index = ordered.IndexOf(to);
        var from = r.From ?? (index > 0 ? ordered[index - 1] : to);

        var after = await documents.GetVersionAsync(r.Id, to, ct);
        var before = await documents.GetVersionAsync(r.Id, from, ct);
        if (before is null || after is null)
        {
            return Errors.Documents.VersionNotFound;
        }

        var (blocks, added, removed) = DocumentDiffer.DiffBlocks(before.Blocks, after.Blocks);
        return new DocumentDiffDto(
            r.Id, from, to,
            before.Title, after.Title,
            added, removed,
            DocumentDiffer.DiffFields(before.Fields, after.Fields),
            blocks);
    }
}
