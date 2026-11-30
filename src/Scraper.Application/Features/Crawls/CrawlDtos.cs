using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Crawls;

public sealed record CrawlCountsDto(
    int Total,
    int Queued,
    int Processing,
    int Retrying,
    int Succeeded,
    int Failed,
    int Dead,
    int Skipped,
    int NewPages,
    int ChangedPages,
    int UnchangedPages)
{
    public int Finished => Succeeded + Failed + Dead + Skipped;
}

public sealed record CrawlErrorDto(string Url, CrawlUrlStatus Status, int Attempts, int? HttpStatus, string? Error, DateTimeOffset UpdatedAt);

public sealed record CrawlDto(
    Guid Id,
    string Site,
    CrawlMode Mode,
    CrawlStatus Status,
    int MaxPages,
    int MaxDepth,
    bool LimitReached,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    CrawlCountsDto Counts);

public sealed record CrawlDetailDto(CrawlDto Crawl, IReadOnlyList<CrawlErrorDto> Errors);

public sealed record SiteDto(
    string Key,
    string Name,
    string Description,
    string BaseUrl,
    FetchMode FetchMode,
    double RequestsPerSecond,
    int MaxPages,
    int MaxDepth);
