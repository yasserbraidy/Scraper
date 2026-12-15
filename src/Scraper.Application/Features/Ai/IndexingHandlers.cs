using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Sites;
using Scraper.Domain.Documents;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Ai;

/// <summary>
/// Job <see cref="AiJobType.ChunkPage"/>: split a page version into chunks and queue their embedding. Idempotent (the chunks
/// of a version are replaced, not appended), so a redelivered or duplicated job gives the same result. A version that is no
/// longer the page's current one is skipped: its successor has its own job.
/// </summary>
public sealed class ChunkPageHandler(
    IChunkRepository chunks,
    IAiJobQueue queue,
    IUnitOfWork uow,
    IOptions<AiOptions> options,
    TimeProvider clock,
    ILogger<ChunkPageHandler> logger) : IAiJobHandler
{
    public AiJobType Type => AiJobType.ChunkPage;

    public async Task HandleAsync(AiJob job, CancellationToken ct)
    {
        var source = await chunks.GetSourceAsync(job.PageVersionId, ct);
        if (source is null || !source.IsCurrentVersion || options.Value.IsExcluded(source.SiteKey))
        {
            logger.LogDebug("Skipping chunking of {Version}: not found, superseded or excluded", job.PageVersionId);
            return;
        }

        var setting = options.Value.ActiveChunking();
        var now = clock.GetUtcNow();
        var drafts = Chunker.Chunk(source.Title, source.Blocks, source.Fields, setting);
        var rows = drafts.Select(d => PageChunk.Create(
            source.PageId, source.PageVersionId, source.VersionNo, d.Index, source.SiteKey, source.Url,
            d.HeadingPath, d.Text, d.TokenCount, AiCacheKey.Hash(d.ForEmbedding), setting.Name, now)).ToList();

        await chunks.ReplaceChunksAsync(source, setting.Name, rows, ct);
        await uow.SaveChangesAsync(ct);
        logger.LogInformation("Chunked {Url} v{Version} into {Count} chunks ({Setting})", source.Url, source.VersionNo, rows.Count, setting.Name);

        if (rows.Count > 0)
        {
            await queue.PublishAsync(AiJob.Create(AiJobType.EmbedChunks, job.PageVersionId), ct);
            await queue.PublishAsync(AiJob.Create(AiJobType.ExtractGraph, job.PageVersionId), ct);
        }
    }
}

/// <summary>
/// Job <see cref="AiJobType.EmbedChunks"/>: embed the chunks of a version that have no vector yet, through the gateway (so
/// unchanged text comes from the content-hash cache and every call is costed). Idempotent: chunks that already have a vector
/// are not selected.
/// </summary>
public sealed class EmbedChunksHandler(
    IChunkRepository chunks,
    AiGateway gateway,
    IUnitOfWork uow,
    IOptions<AiOptions> options,
    TimeProvider clock,
    ILogger<EmbedChunksHandler> logger) : IAiJobHandler
{
    public AiJobType Type => AiJobType.EmbedChunks;

    public async Task HandleAsync(AiJob job, CancellationToken ct)
    {
        var o = options.Value;
        if (o.EmbeddingDimensions != ChunkEmbedding.Dimensions)
        {
            throw new AiProviderException(
                $"Ai:EmbeddingDimensions is {o.EmbeddingDimensions} but the database column is vector({ChunkEmbedding.Dimensions}); change both together (a migration and a re-embed).",
                transient: false);
        }

        var pending = await chunks.GetChunksWithoutEmbeddingAsync(job.PageVersionId, o.ChunkSetting, ct);
        if (pending.Count == 0)
        {
            return;
        }

        var vectors = await gateway.EmbedAsync(
            pending.Select(c => $"{c.HeadingPath}\n{c.Text}").ToList(), AiPurpose.Index, job.JobId, ct);

        if (vectors.Any(v => v.Length != ChunkEmbedding.Dimensions))
        {
            throw new AiProviderException(
                $"The embedding model returned vectors of length {vectors[0].Length}, expected {ChunkEmbedding.Dimensions}.", transient: false);
        }

        var now = clock.GetUtcNow();
        await chunks.AddEmbeddingsAsync(pending.Select((c, i) => ChunkEmbedding.Create(c.Id, o.EmbeddingModel, vectors[i], now)).ToList(), ct);
        await uow.SaveChangesAsync(ct);
        logger.LogInformation("Embedded {Count} chunks of version {Version}", pending.Count, job.PageVersionId);
    }
}

/// <summary>Finds current page versions whose indexing was lost (a failed publish, a purged queue, pages crawled before Phase 2) and queues their jobs again.</summary>
public sealed record ReconcileAiIndexCommand : ICommand<int>;

public sealed class ReconcileAiIndexHandler(
    IChunkRepository chunks,
    IAiJobQueue queue,
    IGraphRepository graph,
    IAiDeadLetterRepository deadLetters,
    ISiteCatalog sites,
    AiIndexingPolicy policy,
    IOptions<AiOptions> options,
    TimeProvider clock,
    ILogger<ReconcileAiIndexHandler> logger) : ICommandHandler<ReconcileAiIndexCommand, int>
{
    private const int BatchSize = 200;
    private static readonly TimeSpan MinAge = TimeSpan.FromMinutes(5);

    public async Task<Domain.Common.Result<int>> Handle(ReconcileAiIndexCommand request, CancellationToken ct)
    {
        var setting = options.Value.ChunkSetting;
        var olderThan = clock.GetUtcNow() - MinAge;
        var published = 0;

        var accept = (UnindexedVersion v) => sites.Find(v.SiteKey) is { } site && policy.ShouldIndex(site, v.Url);
        foreach (var v in await NotDeadAsync(AiJobType.ChunkPage, await chunks.FindVersionsWithoutChunksAsync(setting, olderThan, BatchSize, accept, ct), ct))
        {
            await queue.PublishAsync(AiJob.Create(AiJobType.ChunkPage, v.PageVersionId), ct);
            published++;
        }

        foreach (var v in await NotDeadAsync(AiJobType.EmbedChunks, await chunks.FindVersionsWithoutEmbeddingsAsync(setting, olderThan, BatchSize, ct), ct))
        {
            await queue.PublishAsync(AiJob.Create(AiJobType.EmbedChunks, v.PageVersionId), ct);
            published++;
        }

        foreach (var v in await NotDeadAsync(AiJobType.ExtractGraph, await graph.FindVersionsWithoutExtractionAsync(setting, olderThan, BatchSize, ct), ct))
        {
            await queue.PublishAsync(AiJob.Create(AiJobType.ExtractGraph, v.PageVersionId), ct);
            published++;
        }

        if (published > 0)
        {
            logger.LogInformation("Re-queued {Count} AI indexing jobs", published);
        }

        return published;
    }

    /// <summary>
    /// A job that exhausted its attempts sits in the dead-letter table and is not queued again by the reconciler: retries are
    /// bounded by MaxAttempts, and a person decides whether to requeue (so a failing job cannot loop and keep costing money).
    /// </summary>
    private async Task<IReadOnlyList<UnindexedVersion>> NotDeadAsync(AiJobType type, IReadOnlyList<UnindexedVersion> versions, CancellationToken ct)
    {
        var dead = await deadLetters.GetDeadKeysAsync(versions.Select(v => AiJob.Create(type, v.PageVersionId).Key).ToList(), ct);
        return dead.Count == 0 ? versions : versions.Where(v => !dead.Contains(AiJob.Create(type, v.PageVersionId).Key)).ToList();
    }
}

/// <summary>Queues chunking (and from it embedding and extraction) of every current page version, for example after changing the chunk setting or the embedding model. Enqueue only: no model work happens in the request.</summary>
public sealed record ReindexCommand(string? Site) : ICommand<int>;

public sealed class ReindexHandler(
    IChunkRepository chunks,
    IAiJobQueue queue,
    ISiteCatalog sites,
    AiIndexingPolicy policy) : ICommandHandler<ReindexCommand, int>
{
    public const int MaxVersions = 20000;

    public async Task<Domain.Common.Result<int>> Handle(ReindexCommand request, CancellationToken ct)
    {
        var site = string.IsNullOrWhiteSpace(request.Site) ? null : request.Site;
        if (site is not null && sites.Find(site) is null)
        {
            return Domain.Common.Error.NotFound("ai.unknown_site", $"No site '{site}'.");
        }

        var accept = (UnindexedVersion v) => sites.Find(v.SiteKey) is { } def && policy.ShouldIndex(def, v.Url);
        var versions = await chunks.ListCurrentVersionsAsync(site, MaxVersions, accept, ct);
        foreach (var v in versions)
        {
            await queue.PublishAsync(AiJob.Create(AiJobType.ChunkPage, v.PageVersionId), ct);
        }

        return versions.Count;
    }
}

/// <summary>The current chunks of one page (ids, heading paths): the evidence ids for gold answers.</summary>
public sealed record GetChunksByUrlQuery(string Url) : IQuery<IReadOnlyList<ChunkInfo>>;

public sealed class GetChunksByUrlHandler(IChunkRepository chunks, IOptions<AiOptions> options) : IQueryHandler<GetChunksByUrlQuery, IReadOnlyList<ChunkInfo>>
{
    public async Task<Domain.Common.Result<IReadOnlyList<ChunkInfo>>> Handle(GetChunksByUrlQuery request, CancellationToken ct) =>
        Domain.Common.Result<IReadOnlyList<ChunkInfo>>.Success(await chunks.GetCurrentChunksByUrlAsync(request.Url, options.Value.ChunkSetting, ct));
}
