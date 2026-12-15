using MediatR;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Features.Ai;
using Scraper.Application.Features.Crawls;
using Scraper.Application.Features.Processing;
using Scraper.Infrastructure;
using Scraper.Infrastructure.Messaging;

namespace Scraper.Worker;

/// <summary>Stable identity of this worker process (the container's host name plus a short suffix).</summary>
public static class WorkerIdentity
{
    public static readonly string Host = Environment.GetEnvironmentVariable("HOSTNAME") ?? Environment.MachineName;
    public static readonly string Id = $"{Host}-{Guid.NewGuid().ToString("N")[..6]}";
    public static readonly DateTimeOffset StartedAt = DateTimeOffset.UtcNow;
}

public sealed class WorkerStats
{
    private long _processed;
    public long Processed => Interlocked.Read(ref _processed);
    public void JobFinished() => Interlocked.Increment(ref _processed);
}

/// <summary>
/// Runs one job and applies the outcome to the queue. The worker holds no state of its own: everything it needs is in the
/// message, PostgreSQL and Redis, so any worker can take over any job.
/// </summary>
public sealed class CrawlJobProcessor(
    IServiceScopeFactory scopes,
    IJobQueue queue,
    WorkerStats stats,
    ILogger<CrawlJobProcessor> logger)
{
    /// <returns>True when the message can be acknowledged.</returns>
    public async Task<bool> ProcessAsync(CrawlJob job, bool redelivered, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        if (redelivered)
        {
            logger.LogWarning("Picked up a redelivered job (a previous worker did not finish it): {Url}", job.Url);
        }

        JobDisposition disposition;
        try
        {
            var result = await sender.Send(new ProcessCrawlJobCommand(job, redelivered), ct);
            disposition = result.IsSuccess ? result.Value : new JobDisposition.Completed();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Processing {Url} crashed; applying the retry policy", job.Url);
            disposition = (await sender.Send(new ReportJobCrashCommand(job, $"{ex.GetType().Name}: {ex.Message}"), ct)).Value;
        }

        switch (disposition)
        {
            case JobDisposition.Retry retry:
                await queue.ScheduleAsync(job.NextAttempt(), retry.Delay, ct);
                break;
            case JobDisposition.Defer defer:
                await queue.ScheduleAsync(job, defer.Delay, ct);
                break;
            case JobDisposition.Dead dead:
                await queue.SendToDeadLetterAsync(job, dead.Error, ct);
                break;
        }

        stats.JobFinished();
        return true;
    }
}

/// <summary>Consumes the queue until the host stops. Reconnects are handled by the RabbitMQ client's automatic recovery.</summary>
public sealed class CrawlConsumerService(RabbitMqJobConsumer consumer, CrawlJobProcessor processor, ILogger<CrawlConsumerService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Worker {Worker} starting", WorkerIdentity.Id);
        await consumer.RunAsync(processor.ProcessAsync, stoppingToken);
    }
}

/// <summary>Publishes a heartbeat to Redis so the API can list the workers that are alive.</summary>
public sealed class HeartbeatService(IWorkerRegistry registry, IOptions<RabbitOptions> rabbit, WorkerStats stats, ILogger<HeartbeatService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        do
        {
            try
            {
                await registry.HeartbeatAsync(
                    new WorkerInfo(WorkerIdentity.Id, WorkerIdentity.Host, rabbit.Value.Prefetch, stats.Processed, WorkerIdentity.StartedAt),
                    stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning("Heartbeat failed: {Message}", ex.Message);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

/// <summary>
/// Every few seconds one worker (whoever wins the Redis lock) completes finished crawls, marks vanished pages as removed
/// and re-publishes lost messages. All of it is idempotent, so a second worker doing it too would do no harm.
/// </summary>
public sealed class MaintenanceService(
    IServiceScopeFactory scopes,
    IDistributedLock locks,
    ILogger<MaintenanceService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        var tick = 0;
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var held = await locks.TryAcquireAsync("maintenance", TimeSpan.FromSeconds(20), stoppingToken);
                if (held is null)
                {
                    continue;
                }

                using var scope = scopes.CreateScope();
                var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new MaintainCrawlsCommand(), stoppingToken);
                if (result.IsFailure)
                {
                    logger.LogWarning("Maintenance failed: {Error}", result.Error.Message);
                }

                // Lost AI jobs are looked for once a minute (a pass every 5 s would flood a backed-up queue with duplicates).
                if (++tick % 12 == 0)
                {
                    await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ReconcileAiIndexCommand(), stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning("Maintenance pass failed: {Message}", ex.Message);
            }
        }
    }
}

/// <summary>
/// Runs one AI job (chunk, embed, extract) and applies the outcome to the queue, exactly like <see cref="CrawlJobProcessor"/>:
/// the worker holds no state, so any worker can take over any AI job.
/// </summary>
public sealed class AiJobProcessor(IServiceScopeFactory scopes, IAiJobQueue queue, ILogger<AiJobProcessor> logger)
{
    /// <returns>True when the message can be acknowledged.</returns>
    public async Task<bool> ProcessAsync(AiJob job, bool redelivered, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        if (redelivered)
        {
            logger.LogWarning("Picked up a redelivered AI job (a previous worker did not finish it): {Key}", job.Key);
        }

        var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ProcessAiJobCommand(job), ct);
        var disposition = result.IsSuccess ? result.Value : new JobDisposition.Completed();
        switch (disposition)
        {
            case JobDisposition.Retry retry:
                await queue.ScheduleAsync(job.NextAttempt(), retry.Delay, ct);
                break;
            case JobDisposition.Defer defer:
                await queue.ScheduleAsync(job, defer.Delay, ct);
                break;
            case JobDisposition.Dead dead:
                await queue.SendToDeadLetterAsync(job, dead.Error, ct);
                break;
        }

        return true;
    }
}

/// <summary>Consumes the AI queue until the host stops.</summary>
public sealed class AiConsumerService(RabbitMqAiJobConsumer consumer, AiJobProcessor processor, ILogger<AiConsumerService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Worker {Worker} consuming AI jobs", WorkerIdentity.Id);
        await consumer.RunAsync(processor.ProcessAsync, stoppingToken);
    }
}
