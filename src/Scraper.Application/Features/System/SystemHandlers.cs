using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Domain.Common;
using Scraper.Domain.Enums;

namespace Scraper.Application.Features.System;

// ---- Health ------------------------------------------------------------------------------------------------

public sealed record GetHealthQuery : IQuery<HealthDto>;

public sealed class GetHealthHandler(
    IDependencyHealth dependencies,
    IJobQueue queue,
    IWorkerRegistry workers,
    TimeProvider clock) : IQueryHandler<GetHealthQuery, HealthDto>
{
    public async Task<Result<HealthDto>> Handle(GetHealthQuery request, CancellationToken ct)
    {
        var deps = await dependencies.CheckAsync(ct);
        var healthy = deps.Values.All(v => v);

        var stats = new QueueStats(0, 0, 0, 0);
        var activeWorkers = (IReadOnlyList<ActiveWorker>)[];
        if (healthy)
        {
            // Queue and worker registry live in the very dependencies we just checked.
            stats = await queue.GetStatsAsync(ct);
            activeWorkers = await workers.GetActiveAsync(ct);
        }

        var status = healthy ? "Healthy" : deps.Values.Any(v => v) ? "Degraded" : "Unhealthy";
        return new HealthDto(
            status,
            clock.GetUtcNow(),
            deps,
            new QueueDto(stats.Ready, stats.Retrying, stats.DeadLettered, stats.Ready + stats.Retrying),
            activeWorkers.Count,
            activeWorkers.Select(w => new WorkerDto(w.WorkerId, w.Host, w.Concurrency, w.JobsProcessed, w.StartedAt, w.LastSeen)).ToList());
    }
}

// ---- Dead-letter queue -------------------------------------------------------------------------------------

public sealed record ListDeadLettersQuery(DeadLetterStatus? Status, int Page, int PageSize) : IQuery<PagedResult<DeadLetterDto>>;

public sealed class ListDeadLettersHandler(IDeadLetterRepository deadLetters) : IQueryHandler<ListDeadLettersQuery, PagedResult<DeadLetterDto>>
{
    public async Task<Result<PagedResult<DeadLetterDto>>> Handle(ListDeadLettersQuery r, CancellationToken ct)
    {
        var page = Math.Max(1, r.Page);
        var size = Math.Clamp(r.PageSize, 1, 100);
        var (items, total) = await deadLetters.ListAsync(r.Status, page, size, ct);
        return new PagedResult<DeadLetterDto>(items.Select(DeadLetterMapping.ToDto).ToList(), page, size, total);
    }
}

/// <summary>Admin action: put a dead-lettered URL back on the queue with a fresh attempt counter.</summary>
public sealed record RetryDeadLetterCommand(Guid Id) : ICommand<DeadLetterDto>;

public sealed class RetryDeadLetterHandler(
    IDeadLetterRepository deadLetters,
    ICrawlRepository crawls,
    ICrawlUrlRepository crawlUrls,
    IJobQueue queue,
    IUnitOfWork uow,
    TimeProvider clock) : ICommandHandler<RetryDeadLetterCommand, DeadLetterDto>
{
    public async Task<Result<DeadLetterDto>> Handle(RetryDeadLetterCommand request, CancellationToken ct)
    {
        var dead = await deadLetters.GetAsync(request.Id, ct);
        if (dead is null)
        {
            return Errors.DeadLetters.NotFound;
        }

        if (dead.Status != DeadLetterStatus.Dead)
        {
            return Errors.DeadLetters.AlreadyRetried;
        }

        var now = clock.GetUtcNow();
        var crawl = await crawls.GetAsync(dead.CrawlId, ct);
        if (crawl is { Status: CrawlStatus.Completed })
        {
            crawl.Reopen();
        }

        var row = await crawlUrls.GetAsync(dead.CrawlId, dead.UrlHash, ct);
        row?.Requeue(now);
        dead.MarkRetried(now);
        await uow.SaveChangesAsync(ct);

        await queue.PublishAsync(new CrawlJob(dead.CrawlId, dead.SiteKey, dead.Url, dead.UrlHash, dead.Depth, 0), ct);
        return DeadLetterMapping.ToDto(dead);
    }
}

internal static class DeadLetterMapping
{
    public static DeadLetterDto ToDto(Domain.Entities.DeadLetterJob d) =>
        new(d.Id, d.CrawlId, d.SiteKey, d.Url, d.Attempts, d.LastError, d.Status, d.FailedAt, d.RetriedAt);
}
