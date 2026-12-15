using Scraper.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Features.Ai;
using Scraper.Domain.Documents;
using Scraper.Domain.Enums;
using Scraper.Infrastructure.Crawling;

namespace Scraper.UnitTests;

public class IndexingTests
{
    private static readonly Guid PageId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    private static AiOptions Options() => new()
    {
        EmbeddingModel = "embed-x",
        EmbeddingDimensions = 1536,
        ChunkSetting = "structure",
        ChunkingSettings = { ["structure"] = new ChunkingSettingOptions { Mode = ChunkMode.Structure, MaxTokens = 100 } },
        ExcludedSites = ["remoteok"],
        Prices = { ["embed-x"] = new ModelPrice { InputPerMillion = 1m } }
    };

    private sealed class Rig
    {
        public InMemoryChunks Chunks { get; } = new();
        public RecordingAiQueue Queue { get; } = new();
        public FakeEmbeddingClient Embeddings { get; } = new() { VectorLength = 1536 };
        public InMemoryAiUsage Usage { get; } = new();
        public NoopUnitOfWork Uow { get; } = new();
        public IOptions<AiOptions> Opts { get; } = Microsoft.Extensions.Options.Options.Create(Options());
        public ChunkPageHandler Chunking { get; }
        public EmbedChunksHandler Embedding { get; }

        public Rig()
        {
            var gateway = new AiGateway(new FakeLlmClient(), Embeddings, new InMemoryAiCache(), Usage, new AlwaysAllowLimiter(), Opts, TimeProvider.System, NullLogger<AiGateway>.Instance);
            Chunking = new ChunkPageHandler(Chunks, Queue, Uow, Opts, TimeProvider.System, NullLogger<ChunkPageHandler>.Instance);
            Embedding = new EmbedChunksHandler(Chunks, gateway, Uow, Opts, TimeProvider.System, NullLogger<EmbedChunksHandler>.Instance);
        }

        public Guid AddVersion(int versionNo, bool current, string text, string site = "arbeitnow")
        {
            var id = Guid.NewGuid();
            Chunks.Sources[id] = new ChunkSource(PageId, id, versionNo, site, "https://www.arbeitnow.com/jobs/companies/acme/rust-dev-berlin-123", "Rust dev",
                [ContentBlock.Heading(2, "Role"), ContentBlock.Paragraph(text)], new Dictionary<string, string>(), current);
            return id;
        }
    }

    /// <summary>Chunking a current version stores its chunks with full provenance and queues one embedding job and one graph-extraction job.</summary>
    [Fact]
    public async Task Chunking_stores_chunks_with_provenance_and_queues_embedding()
    {
        var rig = new Rig();
        var version = rig.AddVersion(1, true, "Build services in Rust.");

        await rig.Chunking.HandleAsync(AiJob.Create(AiJobType.ChunkPage, version), CancellationToken.None);

        var chunk = Assert.Single(rig.Chunks.Chunks);
        Assert.Equal((PageId, version, 1, "https://www.arbeitnow.com/jobs/companies/acme/rust-dev-berlin-123", "arbeitnow"), (chunk.PageId, chunk.PageVersionId, chunk.VersionNo, chunk.SourceUrl, chunk.SiteKey));
        Assert.Equal("Rust dev > Role", chunk.HeadingPath);
        Assert.True(chunk.IsCurrent);
        Assert.Equal([AiJobType.EmbedChunks, AiJobType.ExtractGraph], rig.Queue.Published.Select(j => j.Type));
        Assert.All(rig.Queue.Published, j => Assert.Equal(version, j.PageVersionId));
    }

    /// <summary>Running the chunking job twice (a redelivery) leaves one set of chunks, not two.</summary>
    [Fact]
    public async Task Chunking_twice_is_idempotent()
    {
        var rig = new Rig();
        var version = rig.AddVersion(1, true, "Build services in Rust.");
        var job = AiJob.Create(AiJobType.ChunkPage, version);

        await rig.Chunking.HandleAsync(job, CancellationToken.None);
        await rig.Chunking.HandleAsync(job, CancellationToken.None);

        Assert.Single(rig.Chunks.Chunks);
    }

    /// <summary>A version that is no longer the page's current one, and a page of an excluded site, are not chunked.</summary>
    [Fact]
    public async Task Superseded_versions_and_excluded_sites_are_skipped()
    {
        var rig = new Rig();
        var old = rig.AddVersion(1, false, "Old text.");
        var excluded = rig.AddVersion(1, true, "Remote OK text.", site: "remoteok");

        await rig.Chunking.HandleAsync(AiJob.Create(AiJobType.ChunkPage, old), CancellationToken.None);
        await rig.Chunking.HandleAsync(AiJob.Create(AiJobType.ChunkPage, excluded), CancellationToken.None);

        Assert.Empty(rig.Chunks.Chunks);
        Assert.Empty(rig.Queue.Published);
    }

    /// <summary>Re-indexing: when a page gets a new version, the old version's chunks stop being current, so they are never retrieved.</summary>
    [Fact]
    public async Task A_new_version_retires_the_old_versions_chunks()
    {
        var rig = new Rig();
        var v1 = rig.AddVersion(1, true, "Build services in Rust.");
        await rig.Chunking.HandleAsync(AiJob.Create(AiJobType.ChunkPage, v1), CancellationToken.None);
        var v2 = rig.AddVersion(2, true, "Build services in Go.");

        await rig.Chunking.HandleAsync(AiJob.Create(AiJobType.ChunkPage, v2), CancellationToken.None);

        Assert.All(rig.Chunks.Chunks.Where(c => c.PageVersionId == v1), c => Assert.False(c.IsCurrent));
        Assert.All(rig.Chunks.Chunks.Where(c => c.PageVersionId == v2), c => Assert.True(c.IsCurrent));
    }

    /// <summary>Embedding stores one vector per chunk, records the cost, and a second run has nothing left to do.</summary>
    [Fact]
    public async Task Embedding_stores_vectors_once_and_records_cost()
    {
        var rig = new Rig();
        var v1 = rig.AddVersion(1, true, "Build services in Rust.");
        await rig.Chunking.HandleAsync(AiJob.Create(AiJobType.ChunkPage, v1), CancellationToken.None);
        var job = AiJob.Create(AiJobType.EmbedChunks, v1);

        await rig.Embedding.HandleAsync(job, CancellationToken.None);
        await rig.Embedding.HandleAsync(job, CancellationToken.None);

        Assert.Single(rig.Embeddings.Calls);
        var embedding = Assert.Single(rig.Chunks.Embeddings);
        Assert.Equal(1536, embedding.Vector.Length);
        Assert.Equal("embed-x", embedding.Model);
        var usage = Assert.Single(rig.Usage.Rows);
        Assert.Equal(AiPurpose.Index, usage.Purpose);
        Assert.True(usage.CostUsd > 0);
    }

    /// <summary>A changed page re-embeds only what changed: chunk text identical to the previous version comes from the cache and costs nothing.</summary>
    [Fact]
    public async Task Unchanged_chunk_text_is_not_embedded_again_after_a_new_version()
    {
        var rig = new Rig();
        var v1 = rig.AddVersion(1, true, "Build services in Rust.");
        await rig.Chunking.HandleAsync(AiJob.Create(AiJobType.ChunkPage, v1), CancellationToken.None);
        await rig.Embedding.HandleAsync(AiJob.Create(AiJobType.EmbedChunks, v1), CancellationToken.None);
        var v2 = rig.AddVersion(2, true, "Build services in Rust.");

        await rig.Chunking.HandleAsync(AiJob.Create(AiJobType.ChunkPage, v2), CancellationToken.None);
        await rig.Embedding.HandleAsync(AiJob.Create(AiJobType.EmbedChunks, v2), CancellationToken.None);

        Assert.Single(rig.Embeddings.Calls);
        Assert.Equal(2, rig.Chunks.Embeddings.Count);
        Assert.Contains(rig.Usage.Rows, u => u.CacheHit && u.CostUsd == 0m);
    }

    /// <summary>A model whose vectors do not fit the database column fails permanently with a message that explains how to fix it.</summary>
    [Fact]
    public async Task A_dimension_mismatch_is_a_permanent_failure()
    {
        var rig = new Rig();
        rig.Opts.Value.EmbeddingDimensions = 3072;
        var v1 = rig.AddVersion(1, true, "Build services in Rust.");
        await rig.Chunking.HandleAsync(AiJob.Create(AiJobType.ChunkPage, v1), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<AiProviderException>(() => rig.Embedding.HandleAsync(AiJob.Create(AiJobType.EmbedChunks, v1), CancellationToken.None));

        Assert.False(ex.Transient);
        Assert.Contains("vector(1536)", ex.Message);
    }

    // --- which pages are indexed ---

    private sealed class ListCatalog(IReadOnlyList<Scraper.Application.Sites.SiteDefinition> sites) : Scraper.Application.Sites.ISiteCatalog
    {
        public IReadOnlyList<Scraper.Application.Sites.SiteDefinition> All => sites;
        public Scraper.Application.Sites.SiteDefinition? Find(string key) => sites.FirstOrDefault(s => s.Key == key);
    }

    private static Scraper.Application.Sites.ISiteCatalog Catalog() => new ListCatalog(JsonSiteCatalog.Parse(File.ReadAllText(Path.Combine("Fixtures", "sites.json"))));

    /// <summary>Only detail pages are indexed: listing pages change on every crawl and repeat what the detail pages say.</summary>
    [Fact]
    public void Listing_pages_are_not_indexed_but_detail_pages_are()
    {
        var policy = new AiIndexingPolicy(Microsoft.Extensions.Options.Options.Create(Options()));
        var wwr = Catalog().Find("weworkremotely")!;
        var arbeitnow = Catalog().Find("arbeitnow")!;

        Assert.False(policy.ShouldIndex(wwr, "https://weworkremotely.com/remote-jobs"));
        Assert.False(policy.ShouldIndex(wwr, "https://weworkremotely.com/categories/remote-programming-jobs"));
        Assert.True(policy.ShouldIndex(wwr, "https://weworkremotely.com/remote-jobs/acme-senior-rust-engineer"));
        Assert.True(policy.ShouldIndex(wwr, "https://weworkremotely.com/company/acme"));
        Assert.False(policy.ShouldIndex(arbeitnow, "https://www.arbeitnow.com/jobs/locations/remote?page=2"));
        Assert.True(policy.ShouldIndex(arbeitnow, "https://www.arbeitnow.com/jobs/companies/acme/rust-dev-berlin-123"));
    }

    /// <summary>A site listed in Ai:ExcludedSites is never indexed, even on its detail pages.</summary>
    [Fact]
    public void Excluded_sites_are_never_indexed()
    {
        var policy = new AiIndexingPolicy(Microsoft.Extensions.Options.Options.Create(Options()));
        var remoteok = Catalog().Find("remoteok")!;

        Assert.False(policy.ShouldIndex(remoteok, "https://remoteok.com/remote-jobs/rust-engineer-acme-123"));
    }

    /// <summary>The reconciler queues the chunking job of a current version that has no chunks, and the embedding job of chunks without vectors.</summary>
    [Fact]
    public async Task The_reconciler_requeues_lost_indexing_work()
    {
        var rig = new Rig();
        var unchunked = rig.AddVersion(1, true, "Never chunked.");
        var chunked = rig.AddVersion(1, true, "Chunked but not embedded.");
        rig.Chunks.Sources[chunked] = rig.Chunks.Sources[chunked] with { PageId = Guid.NewGuid() };
        await rig.Chunking.HandleAsync(AiJob.Create(AiJobType.ChunkPage, chunked), CancellationToken.None);
        rig.Queue.Published.Clear();
        var handler = new ReconcileAiIndexHandler(rig.Chunks, rig.Queue, new FakeGraph(), new InMemoryAiDeadLetters(), Catalog(), new AiIndexingPolicy(rig.Opts), rig.Opts, TimeProvider.System, NullLogger<ReconcileAiIndexHandler>.Instance);

        var result = await handler.Handle(new ReconcileAiIndexCommand(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains(rig.Queue.Published, j => j.Type == AiJobType.ChunkPage && j.PageVersionId == unchunked);
        Assert.Contains(rig.Queue.Published, j => j.Type == AiJobType.EmbedChunks && j.PageVersionId == chunked);
    }

    /// <summary>A job that was dead-lettered is not queued again by the reconciler (retries stay bounded); other lost work still is.</summary>
    [Fact]
    public async Task The_reconciler_does_not_requeue_dead_lettered_jobs()
    {
        var rig = new Rig();
        var dead = rig.AddVersion(1, true, "Failed for good.");
        var lost = rig.AddVersion(1, true, "Just lost.");
        rig.Queue.Published.Clear();
        var letters = new InMemoryAiDeadLetters();
        letters.Rows.Add(AiDeadLetter.Create(AiJobType.ChunkPage, AiJob.Create(AiJobType.ChunkPage, dead).Key, "{}", 3, "timed out", DateTimeOffset.UtcNow));
        var handler = new ReconcileAiIndexHandler(rig.Chunks, rig.Queue, new FakeGraph(), letters, Catalog(), new AiIndexingPolicy(rig.Opts), rig.Opts, TimeProvider.System, NullLogger<ReconcileAiIndexHandler>.Instance);

        await handler.Handle(new ReconcileAiIndexCommand(), CancellationToken.None);

        Assert.DoesNotContain(rig.Queue.Published, j => j.PageVersionId == dead);
        Assert.Contains(rig.Queue.Published, j => j.Type == AiJobType.ChunkPage && j.PageVersionId == lost);
    }

    /// <summary>The defaults bound the retries: three attempts in total, and a 120 second request budget for the model.</summary>
    [Fact]
    public void Retries_are_bounded_and_the_request_timeout_is_two_minutes()
    {
        var options = new AiOptions();

        Assert.Equal(3, options.MaxAttempts);
        Assert.Equal(120, options.RequestTimeoutSeconds);
    }
}
