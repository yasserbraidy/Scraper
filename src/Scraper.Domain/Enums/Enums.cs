namespace Scraper.Domain.Enums;

public enum UserRole { Viewer = 0, Admin = 1 }

public enum CrawlMode { Full = 0, Incremental = 1 }

public enum CrawlStatus { Running = 0, Completed = 1, Cancelled = 2 }

public enum CrawlUrlStatus
{
    /// <summary>Published to the queue, not picked up yet.</summary>
    Queued = 0,
    /// <summary>A worker is on it right now.</summary>
    Processing = 1,
    /// <summary>Waiting in a retry queue after a transient failure.</summary>
    Retrying = 2,
    Succeeded = 3,
    /// <summary>Permanent failure (4xx, invalid document); not retried.</summary>
    Failed = 4,
    /// <summary>Retries exhausted: parked in the dead-letter queue.</summary>
    Dead = 5,
    /// <summary>Not fetched on purpose (robots.txt, non-HTML, filtered).</summary>
    Skipped = 6
}

/// <summary>What a processed URL turned out to be, relative to what we already had.</summary>
public enum PageOutcome
{
    None = 0,
    New = 1,
    Changed = 2,
    Unchanged = 3,
    NotModified = 4,
    Removed = 5,
    Rejected = 6,
    BlockedByRobots = 7,
    NotHtml = 8
}

public enum PageStatus { Active = 0, Removed = 1 }

public enum FetchMode { Http = 0, Browser = 1 }

public enum DeadLetterStatus { Dead = 0, Retried = 1 }

public enum ContentBlockType { Heading, Paragraph, List, Table, Code, Quote }

/// <summary>What a model call does.</summary>
public enum AiOperation { Embed, Chat }

/// <summary>Why a model call was made; used to split the cost report.</summary>
public enum AiPurpose { Index, Extract, Ask, Eval, Judge }

/// <summary>Kinds of queued model work.</summary>
public enum AiJobType { ChunkPage, EmbedChunks, ExtractGraph, ReconcileGraph }

public enum AiDeadLetterStatus { Dead, Retried }
