using FluentValidation;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Crawling;
using Scraper.Application.Sites;
using Scraper.Domain.Common;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Crawls;

internal static class CrawlMapping
{
    public static async Task<CrawlDto> ToDtoAsync(Crawl crawl, ICrawlUrlRepository urls, CancellationToken ct)
    {
        var byStatus = (await urls.CountByStatusAsync(crawl.Id, ct)).ToDictionary(c => c.Status, c => c.Count);
        var byOutcome = (await urls.CountByOutcomeAsync(crawl.Id, ct)).ToDictionary(c => c.Outcome, c => c.Count);

        int S(CrawlUrlStatus s) => byStatus.GetValueOrDefault(s);
        int O(PageOutcome o) => byOutcome.GetValueOrDefault(o);

        var counts = new CrawlCountsDto(
            byStatus.Values.Sum(),
            S(CrawlUrlStatus.Queued), S(CrawlUrlStatus.Processing), S(CrawlUrlStatus.Retrying),
            S(CrawlUrlStatus.Succeeded), S(CrawlUrlStatus.Failed), S(CrawlUrlStatus.Dead), S(CrawlUrlStatus.Skipped),
            O(PageOutcome.New), O(PageOutcome.Changed), O(PageOutcome.Unchanged) + O(PageOutcome.NotModified));

        return new CrawlDto(
            crawl.Id, crawl.SiteKey, crawl.Mode, crawl.Status, crawl.MaxPages, crawl.MaxDepth,
            crawl.LimitReached, crawl.StartedAt, crawl.FinishedAt, counts);
    }
}

// ---- Start a crawl -------------------------------------------------------------------------------------------

public sealed record StartCrawlCommand(string Site, CrawlMode Mode, int? MaxPages, int? MaxDepth, Guid? RequestedBy)
    : ICommand<CrawlDto>;

public sealed class StartCrawlValidator : AbstractValidator<StartCrawlCommand>
{
    public StartCrawlValidator()
    {
        RuleFor(c => c.Site).NotEmpty();
        RuleFor(c => c.Mode).IsInEnum();
        RuleFor(c => c.MaxPages).InclusiveBetween(1, 100_000).When(c => c.MaxPages.HasValue);
        RuleFor(c => c.MaxDepth).InclusiveBetween(0, 1_000).When(c => c.MaxDepth.HasValue);
    }
}

public sealed class StartCrawlHandler(
    ISiteCatalog sites,
    ICrawlRepository crawls,
    ICrawlUrlRepository crawlUrls,
    CrawlFrontier frontier,
    IUnitOfWork uow,
    TimeProvider clock) : ICommandHandler<StartCrawlCommand, CrawlDto>
{
    public async Task<Result<CrawlDto>> Handle(StartCrawlCommand request, CancellationToken ct)
    {
        var site = sites.Find(request.Site);
        if (site is null)
        {
            return Errors.Sites.NotFound(request.Site);
        }

        var running = (await crawls.ListRunningAsync(ct)).Any(c => c.SiteKey == site.Key);
        if (running)
        {
            return Errors.Crawls.AlreadyRunning(site.Key);
        }

        var crawl = Crawl.Start(
            site.Key, request.Mode,
            Math.Min(request.MaxPages ?? site.MaxPages, site.MaxPages),
            request.MaxDepth ?? site.MaxDepth,
            request.RequestedBy, clock.GetUtcNow());

        await crawls.AddAsync(crawl, ct);
        await uow.SaveChangesAsync(ct);
        await frontier.SeedAsync(crawl, site, ct);

        return await CrawlMapping.ToDtoAsync(crawl, crawlUrls, ct);
    }
}

// ---- Read crawls ---------------------------------------------------------------------------------------------

public sealed record ListCrawlsQuery(string? Site, int Page, int PageSize) : IQuery<PagedResult<CrawlDto>>;

public sealed class ListCrawlsHandler(ICrawlRepository crawls, ICrawlUrlRepository urls)
    : IQueryHandler<ListCrawlsQuery, PagedResult<CrawlDto>>
{
    public async Task<Result<PagedResult<CrawlDto>>> Handle(ListCrawlsQuery request, CancellationToken ct)
    {
        var page = Math.Max(1, request.Page);
        var size = Math.Clamp(request.PageSize, 1, 100);
        var (items, total) = await crawls.ListAsync(request.Site, page, size, ct);
        var dtos = new List<CrawlDto>(items.Count);
        foreach (var crawl in items)
        {
            dtos.Add(await CrawlMapping.ToDtoAsync(crawl, urls, ct));
        }

        return new PagedResult<CrawlDto>(dtos, page, size, total);
    }
}

public sealed record GetCrawlQuery(Guid Id) : IQuery<CrawlDetailDto>;

public sealed class GetCrawlHandler(ICrawlRepository crawls, ICrawlUrlRepository urls) : IQueryHandler<GetCrawlQuery, CrawlDetailDto>
{
    public async Task<Result<CrawlDetailDto>> Handle(GetCrawlQuery request, CancellationToken ct)
    {
        var crawl = await crawls.GetAsync(request.Id, ct);
        if (crawl is null)
        {
            return Errors.Crawls.NotFound;
        }

        var problems = await urls.ListProblemsAsync(crawl.Id, 100, ct);
        return new CrawlDetailDto(
            await CrawlMapping.ToDtoAsync(crawl, urls, ct),
            problems.Select(p => new CrawlErrorDto(p.Url, p.Status, p.Attempts, p.HttpStatus, p.LastError, p.UpdatedAt)).ToList());
    }
}

public sealed record ListSitesQuery : IQuery<IReadOnlyList<SiteDto>>;

public sealed class ListSitesHandler(ISiteCatalog sites) : IQueryHandler<ListSitesQuery, IReadOnlyList<SiteDto>>
{
    public Task<Result<IReadOnlyList<SiteDto>>> Handle(ListSitesQuery request, CancellationToken ct) =>
        Task.FromResult(Result.Success<IReadOnlyList<SiteDto>>(sites.All
            .Select(s => new SiteDto(s.Key, s.Name, s.Description, s.BaseUrl, s.FetchMode, s.RequestsPerSecond, s.MaxPages, s.MaxDepth))
            .ToList()));
}
