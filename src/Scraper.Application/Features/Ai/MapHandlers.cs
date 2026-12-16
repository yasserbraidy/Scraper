using FluentValidation;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Domain.Common;
using Scraper.Domain.Documents;

namespace Scraper.Application.Features.Ai;

public sealed record MapPointDto(Guid Id, string Site, string Url, string Heading, double X, double Y);

/// <summary>A 2D picture of the vector space: each point is a chunk, nearby points mean similar content.</summary>
public sealed record EmbeddingMapDto(int Total, int Shown, double ExplainedX, double ExplainedY, IReadOnlyList<MapPointDto> Points);

public sealed record GetEmbeddingMapQuery(string? Site, int Take) : IQuery<EmbeddingMapDto>;

public sealed class GetEmbeddingMapValidator : AbstractValidator<GetEmbeddingMapQuery>
{
    public GetEmbeddingMapValidator() => RuleFor(q => q.Take).InclusiveBetween(10, 1000);
}

public sealed class GetEmbeddingMapHandler(IChunkRepository chunks, IOptions<AiOptions> options) : IQueryHandler<GetEmbeddingMapQuery, EmbeddingMapDto>
{
    public async Task<Result<EmbeddingMapDto>> Handle(GetEmbeddingMapQuery request, CancellationToken ct)
    {
        var (items, total) = await chunks.GetCurrentVectorsAsync(options.Value.ChunkSetting, request.Site, request.Take, ct);
        var (x, y, ex, ey) = Pca.Project2D(items.Select(i => i.Vector).ToList());
        var points = items.Select((c, i) => new MapPointDto(c.ChunkId, c.SiteKey, c.Url, c.HeadingPath, Math.Round(x[i], 4), Math.Round(y[i], 4))).ToList();
        return new EmbeddingMapDto(total, points.Count, ex, ey, points);
    }
}

/// <summary>One chunk: its text and its embedding (rounded), to show what the model's numbers look like.</summary>
public sealed record ChunkDetailDto(Guid Id, string Site, string Url, string Heading, string Text, int Tokens, string Model, float[] Vector);

public sealed record GetChunkDetailQuery(Guid ChunkId) : IQuery<ChunkDetailDto>;

public sealed class GetChunkDetailHandler(IChunkRepository chunks) : IQueryHandler<GetChunkDetailQuery, ChunkDetailDto>
{
    public async Task<Result<ChunkDetailDto>> Handle(GetChunkDetailQuery request, CancellationToken ct)
    {
        var c = await chunks.GetChunkDetailAsync(request.ChunkId, ct);
        return c is null
            ? Error.NotFound("chunk.not_found", "No such embedded chunk.")
            : new ChunkDetailDto(c.ChunkId, c.SiteKey, c.Url, c.HeadingPath, c.Text, c.TokenCount, c.Model, c.Vector.Select(v => MathF.Round(v, 4)).ToArray());
    }
}
