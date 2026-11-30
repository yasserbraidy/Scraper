using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Application.Abstractions;

/// <summary>Thrown by <see cref="IUnitOfWork"/> when a unique or concurrency constraint rejects a write.</summary>
public sealed class DataConflictException(string message, Exception? inner = null) : Exception(message, inner);

public interface IUnitOfWork
{
    /// <exception cref="DataConflictException">A concurrent writer got there first (unique key or row version).</exception>
    Task SaveChangesAsync(CancellationToken ct);

    /// <summary>Forget every pending change (used before retrying after a <see cref="DataConflictException"/>).</summary>
    void DiscardChanges();
}

public interface IUserRepository
{
    Task<User?> GetByEmailAsync(string email, CancellationToken ct);
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct);
    Task AddAsync(User user, CancellationToken ct);
}

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken ct);
    Task AddAsync(RefreshToken token, CancellationToken ct);
}

public interface ICrawlRepository
{
    Task AddAsync(Crawl crawl, CancellationToken ct);
    Task<Crawl?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Crawl>> ListRunningAsync(CancellationToken ct);
    Task<(IReadOnlyList<Crawl> Items, int Total)> ListAsync(string? siteKey, int page, int pageSize, CancellationToken ct);
    Task MarkLimitReachedAsync(Guid crawlId, CancellationToken ct);

    /// <summary>Atomically moves Running → Completed. False when another worker already did.</summary>
    Task<bool> TryCompleteAsync(Guid crawlId, DateTimeOffset now, CancellationToken ct);
}

public sealed record CrawlStatusCount(CrawlUrlStatus Status, int Count);
public sealed record CrawlOutcomeCount(PageOutcome Outcome, int Count);

public interface ICrawlUrlRepository
{
    Task<CrawlUrl?> GetAsync(Guid crawlId, string urlHash, CancellationToken ct);

    /// <summary>
    /// Inserts the row unless it already exists (INSERT ... ON CONFLICT DO NOTHING). Atomic and immediate: it does
    /// not go through the unit of work, so concurrent workers discovering the same URL cannot both insert it.
    /// </summary>
    Task<bool> AddIfAbsentAsync(CrawlUrl url, CancellationToken ct);

    Task<IReadOnlyList<CrawlStatusCount>> CountByStatusAsync(Guid crawlId, CancellationToken ct);
    Task<IReadOnlyList<CrawlOutcomeCount>> CountByOutcomeAsync(Guid crawlId, CancellationToken ct);
    Task<int> CountNonTerminalAsync(Guid crawlId, CancellationToken ct);
    Task<IReadOnlyList<CrawlUrl>> ListProblemsAsync(Guid crawlId, int take, CancellationToken ct);
    Task<IReadOnlyList<CrawlUrl>> ListStaleQueuedAsync(Guid crawlId, DateTimeOffset olderThan, int take, CancellationToken ct);
}

public interface IPageRepository
{
    Task<Page?> GetByUrlHashAsync(string siteKey, string urlHash, CancellationToken ct);
    Task AddAsync(Page page, CancellationToken ct);
    Task AddVersionAsync(PageVersion version, CancellationToken ct);

    /// <summary>Outgoing link targets of the page's current version (used to keep crawling through unchanged pages).</summary>
    Task<IReadOnlyList<string>> GetCurrentLinkTargetsAsync(Guid pageId, CancellationToken ct);

    /// <summary>Marks active pages of a site not seen in <paramref name="crawlId"/> as removed. Returns how many.</summary>
    Task<int> MarkUnseenAsRemovedAsync(string siteKey, Guid crawlId, DateTimeOffset now, CancellationToken ct);
}

public interface IRawPageRepository
{
    /// <summary>Insert or overwrite the (crawl, URL) row; a retried job replaces its earlier attempt.</summary>
    Task UpsertAsync(RawPage page, CancellationToken ct);
    Task<RawPage?> GetLatestForPageAsync(Guid pageId, CancellationToken ct);
}

public interface IDeadLetterRepository
{
    Task<DeadLetterJob?> GetAsync(Guid id, CancellationToken ct);
    Task<DeadLetterJob?> GetByJobAsync(Guid crawlId, string urlHash, CancellationToken ct);
    Task AddAsync(DeadLetterJob job, CancellationToken ct);
    Task<(IReadOnlyList<DeadLetterJob> Items, int Total)> ListAsync(DeadLetterStatus? status, int page, int pageSize, CancellationToken ct);
}
