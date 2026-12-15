using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Features.Ask;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;
using Scraper.Domain.Graph;

namespace Scraper.Application.Features.Graph;

/// <summary>What kind of page a URL is: a posting (becomes a Job node), a company profile (becomes a Company node) or neither.</summary>
public static class GraphPageKind
{
    public static string? NodeTypeOf(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return null;
        }

        // "/company/<slug>" is a profile; "/jobs/companies/<company>/<slug>" and "/remote-jobs/<slug>" are postings.
        if (segments[0].Equals("company", StringComparison.OrdinalIgnoreCase) && segments.Length == 2)
        {
            return NodeTypes.Company;
        }

        return segments.Any(s => s.Equals("jobs", StringComparison.OrdinalIgnoreCase) || s.Equals("remote-jobs", StringComparison.OrdinalIgnoreCase))
               && segments.Length >= 2
            ? NodeTypes.Job
            : null;
    }
}

/// <summary>
/// Job <see cref="AiJobType.ExtractGraph"/>: turns the chunks of a page version into graph edges. The page's own node and the
/// company field of Phase 1 are mapped directly (no model call); the model only reads the text for skills, places and
/// categories. Everything the model returns is validated against the ontology and rejected if invalid. Idempotent: the version's
/// evidence is replaced, and calls are cached by chunk content and prompt version.
/// </summary>
public sealed class ExtractGraphHandler(
    IChunkRepository chunks,
    IGraphRepository graph,
    AiGateway gateway,
    EntityMerger merger,
    IOptions<AiOptions> options,
    ILogger<ExtractGraphHandler> logger) : IAiJobHandler
{
    public const string PromptVersion = "extract.v3";
    private const int MaxChunksPerVersion = 12;
    private static readonly string JsonSchema = ExtractionSchema.Build();

    public AiJobType Type => AiJobType.ExtractGraph;

    public async Task HandleAsync(AiJob job, CancellationToken ct)
    {
        var source = await chunks.GetSourceAsync(job.PageVersionId, ct);
        if (source is null || !source.IsCurrentVersion || options.Value.IsExcluded(source.SiteKey))
        {
            return;
        }

        var pageType = GraphPageKind.NodeTypeOf(source.Url);
        var rows = await chunks.GetChunksAsync(job.PageVersionId, options.Value.ChunkSetting, ct);
        if (pageType is null || rows.Count == 0)
        {
            // Not a page the ontology describes (a listing, say). Recorded so the reconciler does not retry it forever.
            await graph.ApplyVersionAsync(job.PageVersionId, [], [new GraphLogWrite(null, "skipped", pageType is null ? "page kind not in ontology" : "no chunks")], ct);
            return;
        }

        var page = pageType == NodeTypes.Job
            ? new ResolvedEntity(NodeTypes.Job, source.Url.ToLowerInvariant().TrimEnd('/'), source.Title, EntityResolver.RuleExact)
            : EntityResolver.Resolve(NodeTypes.Company, source.Title);
        var pageProposal = new ProposedNode(pageType, source.Title);
        var edges = new List<GraphEdgeWrite>();
        var logs = new List<GraphLogWrite>();

        // Phase 1 fields: no model needed.
        if (pageType == NodeTypes.Job && source.Fields.TryGetValue("company", out var company) && company.Length > 0)
        {
            var details = rows.FirstOrDefault(c => c.HeadingPath.EndsWith("Details", StringComparison.Ordinal) && c.Text.Contains(company, StringComparison.Ordinal));
            if (details is not null)
            {
                edges.Add(new GraphEdgeWrite(
                    page, EntityResolver.Resolve(NodeTypes.Company, company), EdgeTypes.PostedBy, "{}",
                    details.Id, source.Url, $"company: {company}"));
            }
        }

        if (options.Value.GraphLinkEdges && source.Links is { Count: > 0 })
        {
            edges.AddRange(LinkEdges.Build(source, pageType, page, rows[0]));
        }

        if (pageType == NodeTypes.Company)
        {
            // The ontology has no edge that starts at a Company, so a model could only propose edges the validator must reject.
            // No model call is made; the page stays searchable by RAG. Link edges (not model output) are still stored.
            logs.Add(new GraphLogWrite(null, "skipped", $"company profile page: no ontology edge starts at a Company ({source.Url})"));
            await graph.ApplyVersionAsync(job.PageVersionId, edges, logs, ct);
            logger.LogInformation("Skipped model extraction for company profile {Url} ({Edges} link edges)", source.Url, edges.Count);
            return;
        }

        var system = PromptTemplates.Load(PromptVersion);
        foreach (var chunk in rows.Take(MaxChunksPerVersion))
        {
            var user = $"Page type: {pageType}\nPage title: {source.Title}\nSection: {chunk.HeadingPath}\n\nText:\n{chunk.Text}";
            string text;
            try
            {
                text = (await gateway.CompleteAsync(new LlmRequest(system, user, JsonOutput: true, 800, PromptVersion, JsonSchema, ExtractionSchema.Name), LlmRole.Extraction, AiPurpose.Extract, job.JobId, ct)).Text;
            }
            catch (AiProviderException)
            {
                throw; // transient or permanent: the job policy decides, and the whole version is retried
            }

            var result = OntologyValidator.Validate(text, pageProposal, chunk.Text);
            foreach (var r in result.Rejections)
            {
                logger.LogWarning("Rejected model output for chunk {Chunk}: {Reason} {Detail}", chunk.Id, r.Reason, r.Detail);
                logs.Add(new GraphLogWrite(chunk.Id, "rejected", $"{r.Reason}: {r.Detail}"));
            }

            foreach (var e in result.Edges)
            {
                var s = e.Source.Type == pageType && ReferenceEquals(e.Source, pageProposal) ? page : EntityResolver.Resolve(e.Source.Type, e.Source.Name);
                var t = e.Target.Type == pageType && ReferenceEquals(e.Target, pageProposal) ? page : EntityResolver.Resolve(e.Target.Type, e.Target.Name);
                if (s.Key.Length == 0 || t.Key.Length == 0)
                {
                    logs.Add(new GraphLogWrite(chunk.Id, "rejected", $"empty_key: {e.Source.Name} / {e.Target.Name}"));
                    continue;
                }

                edges.Add(new GraphEdgeWrite(s, t, e.EdgeType, e.PropertiesJson, chunk.Id, source.Url, e.Span));
            }

            logs.Add(new GraphLogWrite(chunk.Id, "stored", null));
        }

        edges = await MergeEntitiesAsync(edges, job.JobId, ct);
        await graph.ApplyVersionAsync(job.PageVersionId, edges, logs, ct);
        logger.LogInformation("Extracted {Edges} edges from {Url} v{Version}", edges.Count, source.Url, source.VersionNo);

        await EmbedNewNodesAsync(job, ct);
    }

    /// <summary>Runs the last-resort merge check once per distinct new name and rewrites the edges that use it.</summary>
    private async Task<List<GraphEdgeWrite>> MergeEntitiesAsync(List<GraphEdgeWrite> edges, Guid jobId, CancellationToken ct)
    {
        var resolved = new Dictionary<(string, string), ResolvedEntity>();
        async Task<ResolvedEntity> One(ResolvedEntity e)
        {
            if (!resolved.TryGetValue((e.Type, e.Key), out var r))
            {
                resolved[(e.Type, e.Key)] = r = await merger.ResolveAsync(e, jobId, ct);
            }

            return r;
        }

        var result = new List<GraphEdgeWrite>(edges.Count);
        foreach (var e in edges)
        {
            result.Add(e with { Source = await One(e.Source), Target = await One(e.Target) });
        }

        return result;
    }

    /// <summary>Gives new nodes an embedding, so a question that names none of them can still be linked by meaning. Idempotent: only nodes without one are selected.</summary>
    private async Task EmbedNewNodesAsync(AiJob job, CancellationToken ct)
    {
        if (options.Value.GraphLinkMaxDistance <= 0)
        {
            return;
        }

        var pending = await graph.GetNodesWithoutEmbeddingAsync(200, ct);
        if (pending.Count == 0)
        {
            return;
        }

        var vectors = await gateway.EmbedAsync(pending.Select(n => $"{n.Type}: {n.Name}").ToList(), AiPurpose.Index, job.JobId, ct);
        if (vectors.Any(v => v.Length != ChunkEmbedding.Dimensions))
        {
            throw new AiProviderException($"The embedding model returned vectors that are not {ChunkEmbedding.Dimensions} long.", transient: false);
        }

        await graph.SetNodeEmbeddingsAsync(pending.Select((n, i) => (n.Id, vectors[i])).ToList(), ct);
    }
}

/// <summary>
/// LINKS_TO edges from the crawler's link table (no model): a posting links to the company profile it points to, and a
/// profile links to the postings it lists. The evidence is the link itself (its URL), attached to the page's first chunk.
/// </summary>
public static class LinkEdges
{
    public const int MaxPerPage = 30;

    public static IEnumerable<GraphEdgeWrite> Build(ChunkSource source, string pageType, ResolvedEntity page, PageChunk evidenceChunk)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in source.Links ?? [])
        {
            var targetType = GraphPageKind.NodeTypeOf(link.TargetUrl);
            var valid = (pageType, targetType) is (NodeTypes.Job, NodeTypes.Company) or (NodeTypes.Company, NodeTypes.Job);
            if (!valid || !seen.Add(link.TargetUrl) || seen.Count > MaxPerPage)
            {
                continue;
            }

            var target = targetType == NodeTypes.Company
                ? EntityResolver.Resolve(NodeTypes.Company, SlugToName(link.TargetUrl))
                : new ResolvedEntity(NodeTypes.Job, link.TargetUrl.ToLowerInvariant().TrimEnd('/'), string.IsNullOrWhiteSpace(link.Text) ? SlugToName(link.TargetUrl) : link.Text.Trim(), EntityResolver.RuleExact);
            if (target.Key.Length == 0 || target.Key == page.Key)
            {
                continue;
            }

            yield return new GraphEdgeWrite(page, target, EdgeTypes.LinksTo, "{}", evidenceChunk.Id, source.Url, $"link: {link.TargetUrl}");
        }
    }

    private static string SlugToName(string url)
    {
        var segments = new Uri(url).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var slug = segments.Length >= 2 && segments[0].Equals("jobs", StringComparison.OrdinalIgnoreCase) && segments.Length >= 3 ? segments[2] : segments[^1];
        return slug.Replace('-', ' ');
    }
}

/// <summary>Job <see cref="AiJobType.ReconcileGraph"/>: removes evidence of superseded chunks and the edges and nodes left without evidence.</summary>
public sealed class ReconcileGraphHandler(IGraphRepository graph) : IAiJobHandler
{
    public AiJobType Type => AiJobType.ReconcileGraph;

    public Task HandleAsync(AiJob job, CancellationToken ct) => graph.PruneAsync(ct);
}
