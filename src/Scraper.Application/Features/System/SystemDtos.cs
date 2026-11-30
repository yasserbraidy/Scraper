using Scraper.Domain.Enums;

namespace Scraper.Application.Features.System;

public sealed record DeadLetterDto(
    Guid Id,
    Guid CrawlId,
    string Site,
    string Url,
    int Attempts,
    string LastError,
    DeadLetterStatus Status,
    DateTimeOffset FailedAt,
    DateTimeOffset? RetriedAt);

public sealed record QueueDto(int Ready, int Retrying, int DeadLettered, int Total);

public sealed record WorkerDto(string Id, string Host, int Concurrency, long JobsProcessed, DateTimeOffset StartedAt, DateTimeOffset LastSeen);

/// <summary>Public health: dependency status, queue length and the workers that are alive.</summary>
public sealed record HealthDto(
    string Status,
    DateTimeOffset Time,
    IReadOnlyDictionary<string, bool> Dependencies,
    QueueDto Queue,
    int ActiveWorkerCount,
    IReadOnlyList<WorkerDto> Workers);
