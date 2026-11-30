using Scraper.Domain.Documents;
using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Documents;

public sealed record DocumentListItemDto(
    Guid Id,
    string Site,
    string Url,
    string Title,
    PageStatus Status,
    int Version,
    string ContentHash,
    DateTimeOffset CrawledAt,
    IReadOnlyDictionary<string, string> Fields);

public sealed record DocumentDto(
    Guid Id,
    string Site,
    string Url,
    string Title,
    PageStatus Status,
    int Version,
    int VersionCount,
    string ContentHash,
    DateTimeOffset CrawledAt,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt,
    DateTimeOffset? RemovedAt,
    IReadOnlyList<ContentBlock> Blocks,
    IReadOnlyDictionary<string, string> Fields,
    int LinkCount);

public sealed record DocumentVersionSummaryDto(
    int VersionNo,
    string Title,
    string ContentHash,
    DateTimeOffset CrawledAt,
    Guid CrawlId,
    bool IsCurrent);

public sealed record DocumentVersionDto(
    Guid DocumentId,
    int VersionNo,
    string Title,
    string ContentHash,
    DateTimeOffset CrawledAt,
    Guid CrawlId,
    bool IsCurrent,
    IReadOnlyList<ContentBlock> Blocks,
    IReadOnlyDictionary<string, string> Fields);

public sealed record OutgoingLinkDto(string TargetUrl, string Text, Guid? TargetDocumentId, string? TargetTitle);

public sealed record IncomingLinkDto(Guid SourceDocumentId, string SourceUrl, string SourceTitle, string Text);

public sealed record DocumentLinksDto(IReadOnlyList<OutgoingLinkDto> Outgoing, IReadOnlyList<IncomingLinkDto> Incoming);

/// <summary>A search hit. <see cref="Snippet"/> is HTML-safe: the page text is escaped, matches are wrapped in &lt;mark&gt;.</summary>
public sealed record SearchHitDto(
    Guid DocumentId,
    string Site,
    string Url,
    string Title,
    string Snippet,
    double Rank,
    int Version,
    DateTimeOffset CrawledAt);

public sealed record RawPageDto(
    Guid PageId,
    Guid CrawlId,
    string Url,
    int StatusCode,
    string? ContentType,
    string? ETag,
    string? LastModified,
    DateTimeOffset FetchedAt,
    int FetchDurationMs,
    string Html);

public sealed record DocumentExportDto(
    Guid Id,
    string Site,
    string Url,
    PageStatus Status,
    int CurrentVersion,
    IReadOnlyList<DocumentVersionDto> Versions);
