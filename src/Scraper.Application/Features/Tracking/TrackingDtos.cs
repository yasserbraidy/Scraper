using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Tracking;

/// <summary>One time bucket of finished jobs, for the live throughput chart.</summary>
public sealed record ThroughputPointDto(DateTimeOffset Time, int Succeeded, int Failed, int Retried, int Skipped);

public sealed record ThroughputDto(int WindowMinutes, int BucketSeconds, int TotalFinished, double PagesPerMinute, IReadOnlyList<ThroughputPointDto> Points);

public sealed record JobDto(
    Guid CrawlId,
    string Site,
    string Url,
    int Depth,
    CrawlUrlStatus Status,
    PageOutcome Outcome,
    int Attempts,
    int? HttpStatus,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    Guid? DocumentId);

public enum ChangeKind { Changed = 0, New = 1, Removed = 2 }

public sealed record ChangeDto(
    Guid DocumentId,
    string Site,
    string Url,
    string Title,
    ChangeKind Kind,
    int VersionNo,
    int? PreviousVersionNo,
    DateTimeOffset At,
    Guid? CrawlId);

/// <summary>A single entry in the activity timeline. <see cref="Type"/> is a stable dotted identifier such as "job.dead".</summary>
public sealed record ActivityEventDto(
    string Type,
    string Severity,
    DateTimeOffset Time,
    string Title,
    string? Detail,
    string? Site,
    string? Url,
    Guid? CrawlId,
    Guid? DocumentId);

public enum DiffKind { Same, Added, Removed }

public sealed record BlockDiffDto(DiffKind Kind, string BlockType, string Text);

public sealed record FieldDiffDto(string Name, string? Before, string? After);

public sealed record DocumentDiffDto(
    Guid DocumentId,
    int FromVersion,
    int ToVersion,
    string? TitleBefore,
    string? TitleAfter,
    int Added,
    int Removed,
    IReadOnlyList<FieldDiffDto> Fields,
    IReadOnlyList<BlockDiffDto> Blocks);
