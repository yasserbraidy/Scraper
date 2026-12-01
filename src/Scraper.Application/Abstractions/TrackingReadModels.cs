using Scraper.Application.Features.Tracking;
using Scraper.Domain.Enums;

namespace Scraper.Application.Abstractions;

/// <summary>Read side for monitoring: throughput, the job tracker, the activity timeline and document changes.</summary>
public interface ITrackingReadRepository
{
    Task<ThroughputDto> GetThroughputAsync(int windowMinutes, int bucketSeconds, DateTimeOffset now, CancellationToken ct);

    Task<PagedResult<JobDto>> ListJobsAsync(
        Guid? crawlId, string? site, CrawlUrlStatus? status, string? urlContains, int page, int pageSize, CancellationToken ct);

    Task<IReadOnlyList<ActivityEventDto>> GetActivityAsync(int take, IReadOnlyCollection<string>? types, CancellationToken ct);

    Task<PagedResult<ChangeDto>> ListChangesAsync(string? site, ChangeKind kind, int page, int pageSize, CancellationToken ct);
}
