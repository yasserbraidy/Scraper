using Scraper.Domain.Common;
using Scraper.Domain.Documents;
using Scraper.Domain.Enums;

namespace Scraper.Domain.Entities;

/// <summary>
/// A page of a site, identified by its normalized URL. The page is the stable identity; every distinct cleaned
/// content it has ever had is a <see cref="PageVersion"/>. Pages that disappear are marked removed, never deleted.
/// </summary>
public sealed class Page : Entity
{
    private Page() { }

    public string SiteKey { get; private set; } = string.Empty;
    public string Url { get; private set; } = string.Empty;
    public string UrlHash { get; private set; } = string.Empty;
    public PageStatus Status { get; private set; }

    public Guid? CurrentVersionId { get; private set; }
    public int CurrentVersionNo { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string ContentHash { get; private set; } = string.Empty;

    /// <summary>Validators from the last successful fetch, replayed as If-None-Match / If-Modified-Since.</summary>
    public string? ETag { get; private set; }
    public string? LastModifiedHeader { get; private set; }

    public DateTimeOffset FirstSeenAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }
    public Guid? LastCrawlId { get; private set; }
    public DateTimeOffset? RemovedAt { get; private set; }

    public static Page Create(string siteKey, string url, string urlHash, DateTimeOffset now) => new()
    {
        SiteKey = siteKey,
        Url = url,
        UrlHash = urlHash,
        Status = PageStatus.Active,
        FirstSeenAt = now,
        LastSeenAt = now
    };

    /// <summary>
    /// Records a successful fetch whose cleaned content is <paramref name="document"/>. Creates version 1 for a new
    /// page, a new version when the content hash differs from the current one, and nothing when it is the same.
    /// </summary>
    /// <returns>The outcome and the new version (null when the content did not change).</returns>
    public (PageOutcome Outcome, PageVersion? Version) ApplyDocument(
        ParsedDocument document,
        string contentHash,
        Guid crawlId,
        DateTimeOffset now,
        string? etag,
        string? lastModified)
    {
        MarkSeen(crawlId, now, etag, lastModified);

        if (CurrentVersionId is not null && string.Equals(ContentHash, contentHash, StringComparison.Ordinal))
        {
            return (PageOutcome.Unchanged, null);
        }

        var isFirst = CurrentVersionId is null;
        var version = PageVersion.Create(Id, CurrentVersionNo + 1, document, contentHash, crawlId, now);
        CurrentVersionId = version.Id;
        CurrentVersionNo = version.VersionNo;
        Title = document.Title;
        ContentHash = contentHash;
        return (isFirst ? PageOutcome.New : PageOutcome.Changed, version);
    }

    /// <summary>The page was seen again and is unchanged (304 or same hash): keep its versions, refresh bookkeeping.</summary>
    public void MarkSeen(Guid crawlId, DateTimeOffset now, string? etag, string? lastModified)
    {
        Status = PageStatus.Active;
        RemovedAt = null;
        LastSeenAt = now;
        LastCrawlId = crawlId;
        ETag = etag ?? ETag;
        LastModifiedHeader = lastModified ?? LastModifiedHeader;
    }

    public void MarkRemoved(DateTimeOffset now)
    {
        if (Status == PageStatus.Removed)
        {
            return;
        }

        Status = PageStatus.Removed;
        RemovedAt = now;
    }
}

/// <summary>One immutable snapshot of a page's cleaned content. Old versions are kept forever.</summary>
public sealed class PageVersion : Entity
{
    private PageVersion() { }

    public Guid PageId { get; private set; }
    public int VersionNo { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public IReadOnlyList<ContentBlock> Blocks { get; private set; } = [];
    public IReadOnlyDictionary<string, string> Fields { get; private set; } = new Dictionary<string, string>();
    public string PlainText { get; private set; } = string.Empty;
    public string ContentHash { get; private set; } = string.Empty;
    public Guid CrawlId { get; private set; }
    public DateTimeOffset CrawledAt { get; private set; }
    public List<PageLink> Links { get; private set; } = [];

    public static PageVersion Create(Guid pageId, int versionNo, ParsedDocument document, string contentHash, Guid crawlId, DateTimeOffset now)
    {
        var version = new PageVersion
        {
            PageId = pageId,
            VersionNo = versionNo,
            Title = document.Title,
            Blocks = document.Blocks,
            Fields = document.Fields,
            PlainText = document.PlainText,
            ContentHash = contentHash,
            CrawlId = crawlId,
            CrawledAt = now
        };
        version.Links = document.Links.Select(l => PageLink.Create(version.Id, l)).ToList();
        return version;
    }
}

/// <summary>A hyperlink found on a page version: source (via the version), target URL and anchor text.</summary>
public sealed class PageLink : Entity
{
    private PageLink() { }

    public Guid PageVersionId { get; private set; }
    public string TargetUrl { get; private set; } = string.Empty;
    public string TargetUrlHash { get; private set; } = string.Empty;
    public string Text { get; private set; } = string.Empty;

    public static PageLink Create(Guid versionId, ExtractedLink link) => new()
    {
        PageVersionId = versionId,
        TargetUrl = link.TargetUrl,
        TargetUrlHash = ContentHasher.HashUrl(link.TargetUrl),
        Text = link.Text
    };
}
