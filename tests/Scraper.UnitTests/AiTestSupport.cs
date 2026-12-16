using Scraper.Application.Abstractions;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.UnitTests;

/// <summary>Counts embedding calls and returns a deterministic vector per text; never touches the network.</summary>
internal sealed class FakeEmbeddingClient : IEmbeddingClient
{
    public List<IReadOnlyList<string>> Calls { get; } = [];
    public string? LastModel { get; private set; }
    public int? LastDimensions { get; private set; }

    /// <summary>Length of the returned vectors (the database column is 1536 wide).</summary>
    public int VectorLength { get; set; } = 2;

    public Task<EmbeddingResult> EmbedAsync(IReadOnlyList<string> inputs, string model, int? dimensions, CancellationToken ct)
    {
        Calls.Add(inputs);
        LastModel = model;
        LastDimensions = dimensions;
        var vectors = inputs.Select(t => Enumerable.Range(0, VectorLength).Select(i => i == 0 ? t.Length : 0.5f).ToArray()).ToList();
        return Task.FromResult(new EmbeddingResult(vectors, inputs.Sum(t => t.Length), model));
    }
}

/// <summary>Base for fake chat clients: counts calls and returns <see cref="Reply"/>.</summary>
internal abstract class FakeLlmClientBase : ILlmClient
{
    public int Calls { get; private set; }
    public LlmRequest? LastRequest { get; private set; }
    public abstract string Reply { get; }

    public Task<LlmResponse> CompleteAsync(LlmRequest request, string model, CancellationToken ct)
    {
        Calls++;
        LastRequest = request;
        return Task.FromResult(new LlmResponse(Reply, 100, 20, model));
    }
}

/// <summary>Returns a fixed answer (or throws) and counts calls; never touches the network.</summary>
internal sealed class FakeLlmClient : ILlmClient
{
    public int Calls { get; private set; }
    public string? LastModel { get; private set; }
    public Exception? Throw { get; set; }

    /// <summary>What the provider says the model is called in its reply (real providers answer with a dated snapshot name).</summary>
    public string ModelSuffix { get; set; } = string.Empty;

    public string Reply { get; set; } = "{\"ok\":true}";

    /// <summary>Report the reply as cut off at the output limit, as a provider does when it stops for length.</summary>
    public bool Truncated { get; set; }

    public Task<LlmResponse> CompleteAsync(LlmRequest request, string model, CancellationToken ct)
    {
        Calls++;
        LastModel = model;
        if (Throw is not null)
        {
            throw Throw;
        }

        return Task.FromResult(new LlmResponse(Reply, 1000, 200, model + ModelSuffix, Truncated));
    }
}

internal sealed class InMemoryAiCache : IAiCache
{
    public Dictionary<string, AiCacheEntry> Entries { get; } = [];

    public Task<AiCacheEntry?> GetAsync(string key, CancellationToken ct) => Task.FromResult(Entries.GetValueOrDefault(key));

    public Task<IReadOnlyDictionary<string, AiCacheEntry>> GetManyAsync(IReadOnlyCollection<string> keys, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, AiCacheEntry>>(keys.Where(Entries.ContainsKey).ToDictionary(k => k, k => Entries[k]));

    public Task AddIfAbsentAsync(AiCacheEntry entry, CancellationToken ct)
    {
        Entries.TryAdd(entry.Key, entry);
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryAiUsage : IAiUsageRecorder
{
    public List<AiUsage> Rows { get; } = [];

    public Task RecordAsync(AiUsage usage, CancellationToken ct)
    {
        Rows.Add(usage);
        return Task.CompletedTask;
    }

    public Task<decimal> GetSpendSinceAsync(DateTimeOffset since, CancellationToken ct) =>
        Task.FromResult(Rows.Where(r => r.At >= since).Sum(r => r.CostUsd));
}

internal sealed class AlwaysAllowLimiter : IDomainRateLimiter
{
    public Task<TimeSpan> TryAcquireAsync(string host, double requestsPerSecond, CancellationToken ct) => Task.FromResult(TimeSpan.Zero);
    public Task PenalizeAsync(string host, TimeSpan duration, CancellationToken ct) => Task.CompletedTask;
}

internal sealed class InMemoryAiDeadLetters : IAiDeadLetterRepository
{
    public List<AiDeadLetter> Rows { get; } = [];
    public Task<AiDeadLetter?> GetByKeyAsync(string jobKey, CancellationToken ct) => Task.FromResult(Rows.FirstOrDefault(r => r.JobKey == jobKey));

    public Task<IReadOnlySet<string>> GetDeadKeysAsync(IReadOnlyCollection<string> jobKeys, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<string>>(Rows.Where(r => r.Status == AiDeadLetterStatus.Dead && jobKeys.Contains(r.JobKey)).Select(r => r.JobKey).ToHashSet());

    public Task AddAsync(AiDeadLetter job, CancellationToken ct)
    {
        Rows.Add(job);
        return Task.CompletedTask;
    }
}

internal sealed class NoopUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task SaveChangesAsync(CancellationToken ct)
    {
        Saves++;
        return Task.CompletedTask;
    }

    public void DiscardChanges() { }
}

internal sealed class RecordingAiQueue : IAiJobQueue
{
    public List<AiJob> Published { get; } = [];

    public Task PublishAsync(AiJob job, CancellationToken ct)
    {
        Published.Add(job);
        return Task.CompletedTask;
    }

    public Task ScheduleAsync(AiJob job, TimeSpan delay, CancellationToken ct) => Task.CompletedTask;
    public Task SendToDeadLetterAsync(AiJob job, string error, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>In-memory stand-in for the chunk repository with the same replace / re-index semantics as the SQL one.</summary>
internal sealed class InMemoryChunks : IChunkRepository
{
    public Dictionary<Guid, ChunkSource> Sources { get; } = [];
    public List<PageChunk> Chunks { get; } = [];
    public List<ChunkEmbedding> Embeddings { get; } = [];

    public Task<(IReadOnlyList<ChunkVector> Items, int Total)> GetCurrentVectorsAsync(string setting, string? site, int take, CancellationToken ct)
    {
        var items = (from c in Chunks
                     join e in Embeddings on c.Id equals e.ChunkId
                     where c.IsCurrent && c.ChunkSetting == setting && (site is null || c.SiteKey == site)
                     select new ChunkVector(c.Id, c.SiteKey, c.SourceUrl, c.HeadingPath, e.Vector)).ToList();
        return Task.FromResult<(IReadOnlyList<ChunkVector>, int)>((items.Take(take).ToList(), items.Count));
    }

    public Task<ChunkDetail?> GetChunkDetailAsync(Guid chunkId, CancellationToken ct)
    {
        var c = Chunks.FirstOrDefault(x => x.Id == chunkId);
        var e = Embeddings.FirstOrDefault(x => x.ChunkId == chunkId);
        return Task.FromResult(c is null || e is null ? null : new ChunkDetail(c.Id, c.SiteKey, c.SourceUrl, c.HeadingPath, c.Text, c.TokenCount, e.Model, e.Vector));
    }

    public Task<ChunkSource?> GetSourceAsync(Guid pageVersionId, CancellationToken ct) => Task.FromResult(Sources.GetValueOrDefault(pageVersionId));

    public Task ReplaceChunksAsync(ChunkSource source, string setting, IReadOnlyList<PageChunk> chunks, CancellationToken ct)
    {
        Chunks.RemoveAll(c => c.PageVersionId == source.PageVersionId && c.ChunkSetting == setting);
        foreach (var other in Chunks.Where(c => c.PageId == source.PageId && c.PageVersionId != source.PageVersionId))
        {
            other.Supersede();
        }

        Chunks.AddRange(chunks);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<UnindexedVersion>> ListCurrentVersionsAsync(string? site, int take, Func<UnindexedVersion, bool> accept, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<UnindexedVersion>>(Sources.Values
            .Where(s => s.IsCurrentVersion && (site is null || s.SiteKey == site))
            .Select(s => new UnindexedVersion(s.PageVersionId, s.SiteKey, s.Url)).Where(accept).Take(take).ToList());

    public Task<IReadOnlyList<ChunkInfo>> GetCurrentChunksByUrlAsync(string url, string setting, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ChunkInfo>>(Chunks.Where(c => c.SourceUrl == url && c.IsCurrent && c.ChunkSetting == setting)
            .OrderBy(c => c.ChunkIndex).Select(c => new ChunkInfo(c.Id, c.ChunkIndex, c.HeadingPath, c.TokenCount, c.Text)).ToList());

    public Task<IReadOnlyList<PageChunk>> GetChunksAsync(Guid pageVersionId, string setting, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PageChunk>>(Chunks.Where(c => c.PageVersionId == pageVersionId && c.ChunkSetting == setting).OrderBy(c => c.ChunkIndex).ToList());

    public Task<IReadOnlyList<PageChunk>> GetChunksWithoutEmbeddingAsync(Guid pageVersionId, string setting, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PageChunk>>(Chunks
            .Where(c => c.PageVersionId == pageVersionId && c.ChunkSetting == setting && Embeddings.All(e => e.ChunkId != c.Id))
            .OrderBy(c => c.ChunkIndex).ToList());

    public Task AddEmbeddingsAsync(IReadOnlyList<ChunkEmbedding> embeddings, CancellationToken ct)
    {
        Embeddings.AddRange(embeddings);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<UnindexedVersion>> FindVersionsWithoutChunksAsync(string setting, DateTimeOffset olderThan, int take, Func<UnindexedVersion, bool> accept, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<UnindexedVersion>>(Sources.Values
            .Where(s => s.IsCurrentVersion && Chunks.All(c => c.PageVersionId != s.PageVersionId))
            .Select(s => new UnindexedVersion(s.PageVersionId, s.SiteKey, s.Url)).Where(accept).Take(take).ToList());

    public Task<IReadOnlyList<UnindexedVersion>> FindVersionsWithoutEmbeddingsAsync(string setting, DateTimeOffset olderThan, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<UnindexedVersion>>(Chunks
            .Where(c => c.IsCurrent && Embeddings.All(e => e.ChunkId != c.Id))
            .GroupBy(c => (c.PageVersionId, c.SiteKey, c.SourceUrl))
            .Select(g => new UnindexedVersion(g.Key.PageVersionId, g.Key.SiteKey, g.Key.SourceUrl)).Take(take).ToList());
}

/// <summary>Search stand-in: returns the configured candidates, filtered by site, in the order given (that order is the rank).</summary>
internal sealed class FakeChunkSearch : IChunkSearch
{
    public List<ChunkCandidate> Keyword { get; } = [];
    public List<ChunkCandidate> Vector { get; } = [];
    public int KeywordCalls { get; private set; }
    public int VectorCalls { get; private set; }

    public Task<IReadOnlyList<ChunkCandidate>> KeywordAsync(string tsQuery, string? site, string setting, int limit, CancellationToken ct)
    {
        KeywordCalls++;
        return Task.FromResult<IReadOnlyList<ChunkCandidate>>(Keyword.Where(c => site is null || c.SiteKey == site).Take(limit).ToList());
    }

    public Task<IReadOnlyList<ChunkCandidate>> VectorAsync(float[] embedding, string? site, string setting, int limit, CancellationToken ct)
    {
        VectorCalls++;
        return Task.FromResult<IReadOnlyList<ChunkCandidate>>(Vector.Where(c => site is null || c.SiteKey == site).Take(limit).ToList());
    }

    public Task<IReadOnlyList<string>> IndexedSitesAsync(string setting, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>(Keyword.Concat(Vector).Select(c => c.SiteKey).Distinct().OrderBy(s => s).ToList());

    public static ChunkCandidate Chunk(string site, string text, string path = "Job > Role", double score = 1) =>
        new(Guid.NewGuid(), site, $"https://{site}.test/{Guid.NewGuid():N}", path, text, 1, score);
}


/// <summary>Graph store stand-in: records what is written and returns configured reads. (The SQL itself is checked against PostgreSQL.)</summary>
internal sealed class FakeGraph : IGraphRepository
{
    public List<(Guid Version, IReadOnlyList<GraphEdgeWrite> Edges, IReadOnlyList<GraphLogWrite> Logs)> Applied { get; } = [];
    public List<UnindexedVersion> WithoutExtraction { get; } = [];
    public List<GraphNodeHit> Seeds { get; } = [];
    public SubgraphDto Subgraph { get; set; } = new([], [], []);
    public string? LinkedQuestion { get; private set; }
    public int? TraversedDepth { get; private set; }
    public int Pruned { get; private set; }

    public Task ApplyVersionAsync(Guid pageVersionId, IReadOnlyList<GraphEdgeWrite> edges, IReadOnlyList<GraphLogWrite> logs, CancellationToken ct)
    {
        Applied.Add((pageVersionId, edges, logs));
        return Task.CompletedTask;
    }

    public List<GraphNodeCandidate> Candidates { get; } = [];

    public Task<IReadOnlyList<GraphNodeCandidate>> FindMergeCandidatesAsync(string type, string key, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<GraphNodeCandidate>>(Candidates);

    public List<GraphNodeToEmbed> NodesToEmbed { get; } = [];
    public List<(Guid NodeId, float[] Vector)> StoredEmbeddings { get; } = [];
    public List<GraphNodeHit> VectorLinked { get; } = [];
    public float[]? LinkedVector { get; private set; }

    public Task<IReadOnlyList<GraphNodeToEmbed>> GetNodesWithoutEmbeddingAsync(int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<GraphNodeToEmbed>>(NodesToEmbed);

    public Task SetNodeEmbeddingsAsync(IReadOnlyList<(Guid NodeId, float[] Vector)> embeddings, CancellationToken ct)
    {
        StoredEmbeddings.AddRange(embeddings);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<GraphNodeHit>> LinkByVectorAsync(float[] vector, double maxDistance, int take, CancellationToken ct)
    {
        LinkedVector = vector;
        return Task.FromResult<IReadOnlyList<GraphNodeHit>>(VectorLinked);
    }

    public Task PruneAsync(CancellationToken ct)
    {
        Pruned++;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<UnindexedVersion>> FindVersionsWithoutExtractionAsync(string setting, DateTimeOffset olderThan, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<UnindexedVersion>>(WithoutExtraction);

    public Task<IReadOnlyList<GraphNodeHit>> LinkEntitiesAsync(string normalizedQuestion, int take, CancellationToken ct)
    {
        LinkedQuestion = normalizedQuestion;
        return Task.FromResult<IReadOnlyList<GraphNodeHit>>(Seeds);
    }

    public List<GraphNodeHit> FuzzySeeds { get; } = [];
    public string? FuzzyQuestion { get; private set; }

    public Task<IReadOnlyList<GraphNodeHit>> LinkFuzzyAsync(string normalizedText, int take, CancellationToken ct)
    {
        FuzzyQuestion = normalizedText;
        return Task.FromResult<IReadOnlyList<GraphNodeHit>>(FuzzySeeds);
    }

    public Task<SubgraphDto> TraverseAsync(IReadOnlyList<Guid> seeds, int depth, int maxEdges, CancellationToken ct)
    {
        TraversedDepth = depth;
        return Task.FromResult(Subgraph);
    }

    public Task<IReadOnlyList<GraphNodeHit>> SearchNodesAsync(string text, string? type, int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<GraphNodeHit>>([]);
    public Task<GraphStats> GetStatsAsync(CancellationToken ct) => Task.FromResult(new GraphStats(0, 0, 0, new Dictionary<string, long>(), new Dictionary<string, long>(), 0));
    public Task<IReadOnlyList<GraphMergeSample>> SampleMergesAsync(int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<GraphMergeSample>>([]);
}
