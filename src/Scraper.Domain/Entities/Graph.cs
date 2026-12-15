using Scraper.Domain.Common;

namespace Scraper.Domain.Entities;

/// <summary>A node of the knowledge graph. (Type, Key) is unique: two mentions with the same key are one node.</summary>
public sealed class KgNode : Entity
{
    private KgNode() { }

    public string Type { get; private set; } = string.Empty;
    public string Key { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Embedding of "Type: Name", set by the extraction job; used to link questions to nodes by meaning. Null until embedded.</summary>
    public float[]? Embedding { get; private set; }
}

/// <summary>A spelling of a node seen in a page. <see cref="Normalized"/> is what entity linking matches questions against.</summary>
public sealed class KgAlias : Entity
{
    private KgAlias() { }

    public Guid NodeId { get; private set; }
    public string Alias { get; private set; } = string.Empty;
    public string Normalized { get; private set; } = string.Empty;
}

/// <summary>A typed edge. (Source, Target, Type) is unique. Properties are a small JSON object (for example {"kind":"required"}).</summary>
public sealed class KgEdge : Entity
{
    private KgEdge() { }

    public Guid SourceId { get; private set; }
    public Guid TargetId { get; private set; }
    public string Type { get; private set; } = string.Empty;
    public string Properties { get; private set; } = "{}";
}

/// <summary>Why an edge exists: the chunk and the verbatim span that state it. An edge with no evidence row is deleted.</summary>
public sealed class KgEvidence : Entity
{
    private KgEvidence() { }

    public Guid EdgeId { get; private set; }
    public Guid ChunkId { get; private set; }
    public Guid PageVersionId { get; private set; }
    public string SourceUrl { get; private set; } = string.Empty;
    public string Span { get; private set; } = string.Empty;
}

/// <summary>One entity-resolution decision: this spelling was merged into this node by this rule.</summary>
public sealed class KgMergeLog : Entity
{
    private KgMergeLog() { }

    public Guid NodeId { get; private set; }
    public string MergedName { get; private set; } = string.Empty;
    public string Rule { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
}

/// <summary>What happened to the model output of one chunk: stored, or rejected (and why).</summary>
public sealed class KgExtractionLog : Entity
{
    private KgExtractionLog() { }

    public Guid PageVersionId { get; private set; }
    public Guid? ChunkId { get; private set; }
    public string Status { get; private set; } = string.Empty;
    public string? Error { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
