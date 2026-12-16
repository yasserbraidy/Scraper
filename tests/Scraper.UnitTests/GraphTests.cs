using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Features.Ai;
using Scraper.Application.Features.Ask;
using Scraper.Application.Features.Graph;
using Scraper.Domain.Documents;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;
using Scraper.Domain.Graph;

namespace Scraper.UnitTests;

public class GraphTests
{
    // --- ontology ---

    /// <summary>Only the six extracted edge types of the ontology exist, each between its own endpoint types and in one direction.</summary>
    [Fact]
    public void The_ontology_allows_only_declared_edges_between_declared_endpoints()
    {
        Assert.True(Ontology.IsAllowed(EdgeTypes.RequiresSkill, NodeTypes.Job, NodeTypes.Skill));
        Assert.False(Ontology.IsAllowed(EdgeTypes.RequiresSkill, NodeTypes.Skill, NodeTypes.Job));
        Assert.False(Ontology.IsAllowed(EdgeTypes.PostedBy, NodeTypes.Job, NodeTypes.Skill));
        Assert.False(Ontology.IsAllowed("KNOWS", NodeTypes.Job, NodeTypes.Company));
        Assert.Equal(8, Ontology.EdgeTypeNames.Count); // seven extracted types (with HAS_SALARY) plus LINKS_TO from the link table
        Assert.True(Ontology.IsAllowed(EdgeTypes.LinksTo, NodeTypes.Company, NodeTypes.Job));
        Assert.False(Ontology.IsAllowed(EdgeTypes.LinksTo, NodeTypes.Skill, NodeTypes.Job));
        Assert.Equal(6, NodeTypes.All.Count); // Job, Company, Skill, Location, Category, Seniority
        Assert.True(Ontology.IsAllowed(EdgeTypes.HasSeniority, NodeTypes.Job, NodeTypes.Seniority));
        Assert.True(Ontology.IsAllowed(EdgeTypes.PartOf, NodeTypes.Skill, NodeTypes.Skill));
        Assert.False(Ontology.IsEdgeType("HQ_IN"));
    }

    // --- validator ---

    private static readonly ProposedNode Page = new(NodeTypes.Job, "Rust dev");
    private const string ChunkText = "We need five years of Rust and experience with Kubernetes. Based in Berlin, remote friendly.";

    private static string Output(object nodes, object edges) => JsonSerializer.Serialize(new { nodes, edges });

    /// <summary>A well-formed output with verbatim spans becomes validated edges with their allowed properties.</summary>
    [Fact]
    public void Valid_output_becomes_edges_with_properties()
    {
        var json = Output(
            new[] { new { @ref = "n1", type = "Skill", name = "Kubernetes" }, new { @ref = "n2", type = "Location", name = "Berlin" } },
            new object[]
            {
                new { type = "REQUIRES_SKILL", source = "PAGE", target = "n1", props = new { kind = "required", junk = 1 }, span = "experience with Kubernetes" },
                new { type = "LOCATED_IN", source = "PAGE", target = "n2", props = new { remote = true }, span = "Based in Berlin, remote friendly" }
            });

        var result = OntologyValidator.Validate(json, Page, ChunkText);

        Assert.Empty(result.Rejections);
        Assert.Equal(2, result.Edges.Count);
        Assert.Equal("{\"kind\":\"required\"}", result.Edges[0].PropertiesJson);
        Assert.Equal("{\"remote\":true}", result.Edges[1].PropertiesJson);
        Assert.Same(Page, result.Edges[0].Source);
    }

    /// <summary>Free-form edge types, wrong endpoint types and unknown node types are rejected, never stored.</summary>
    [Fact]
    public void Free_form_types_and_wrong_endpoints_are_rejected()
    {
        var json = Output(
            new object[]
            {
                new { @ref = "n1", type = "Skill", name = "Rust" },
                new { @ref = "n2", type = "Person", name = "Dana" },
                new { @ref = "n3", type = "Job", name = "Other job" }
            },
            new object[]
            {
                new { type = "LOVES", source = "PAGE", target = "n1", span = "five years of Rust" },
                new { type = "POSTED_BY", source = "PAGE", target = "n1", span = "five years of Rust" },
                new { type = "REQUIRES_SKILL", source = "n1", target = "PAGE", span = "five years of Rust" },
                new { type = "REQUIRES_SKILL", source = "PAGE", target = "n2", span = "five years of Rust" }
            });

        var result = OntologyValidator.Validate(json, Page, ChunkText);

        Assert.Empty(result.Edges);
        Assert.Equal(
            ["unknown_node_type", "unknown_node_type", "unknown_edge_type", "endpoint_types_not_allowed", "endpoint_types_not_allowed", "unknown_node_ref"],
            result.Rejections.Select(r => r.Reason));
    }

    /// <summary>An edge whose span is not a verbatim part of the chunk is rejected, so nothing in the graph lacks real evidence.</summary>
    [Fact]
    public void A_span_that_is_not_in_the_chunk_is_rejected()
    {
        var json = Output(
            new[] { new { @ref = "n1", type = "Skill", name = "Go" } },
            new[] { new { type = "REQUIRES_SKILL", source = "PAGE", target = "n1", props = new { kind = "required" }, span = "five years of Go" } });

        var result = OntologyValidator.Validate(json, Page, ChunkText);

        Assert.Empty(result.Edges);
        Assert.Equal("span_not_in_chunk", Assert.Single(result.Rejections).Reason);
    }

    /// <summary>Output that is not JSON is rejected as a whole rather than throwing.</summary>
    [Fact]
    public void Output_that_is_not_json_is_rejected()
    {
        var result = OntologyValidator.Validate("sure! here is the graph", Page, ChunkText);

        Assert.Empty(result.Edges);
        Assert.Equal("invalid_json", Assert.Single(result.Rejections).Reason);
    }

    /// <summary>An invalid property value (kind other than required/nice_to_have) is dropped, not stored.</summary>
    [Fact]
    public void Invalid_property_values_are_dropped()
    {
        var json = Output(
            new[] { new { @ref = "n1", type = "Skill", name = "Rust" } },
            new[] { new { type = "REQUIRES_SKILL", source = "PAGE", target = "n1", props = new { kind = "mandatory" }, span = "five years of Rust" } });

        var result = OntologyValidator.Validate(json, Page, ChunkText);

        Assert.Equal("{}", Assert.Single(result.Edges).PropertiesJson);
    }

    // --- entity resolution ---

    /// <summary>Company names that differ only in case, punctuation or legal suffix resolve to one key (rule: suffix).</summary>
    [Theory]
    [InlineData("Acme GmbH", "Acme Inc.", "acme")]
    [InlineData("ACME", "Acme, Ltd", "acme")]
    [InlineData("Bright!Tax", "Bright Tax LLC", "bright tax")]
    public void Company_names_merge_across_suffixes(string a, string b, string key)
    {
        Assert.Equal(key, EntityResolver.Resolve(NodeTypes.Company, a).Key);
        Assert.Equal(key, EntityResolver.Resolve(NodeTypes.Company, b).Key);
    }

    /// <summary>Skill and location aliases map to one key, and the rule that did it is reported.</summary>
    [Fact]
    public void Aliases_merge_with_a_named_rule()
    {
        var js = EntityResolver.Resolve(NodeTypes.Skill, "JS");
        var munich = EntityResolver.Resolve(NodeTypes.Location, "München");

        Assert.Equal(("javascript", EntityResolver.RuleAlias), (js.Key, js.Rule));
        Assert.Equal(EntityResolver.Resolve(NodeTypes.Skill, "JavaScript").Key, js.Key);
        Assert.Equal("munich", munich.Key);
    }

    /// <summary>Different types never merge and unrelated names stay apart (no fuzzy matching): Go the skill is not a company called Go.</summary>
    [Fact]
    public void Different_entities_are_not_merged()
    {
        Assert.NotEqual(EntityResolver.Resolve(NodeTypes.Skill, "Go").Key + NodeTypes.Skill, EntityResolver.Resolve(NodeTypes.Company, "Go").Key + NodeTypes.Company);
        Assert.NotEqual(EntityResolver.Resolve(NodeTypes.Company, "Acme Robotics").Key, EntityResolver.Resolve(NodeTypes.Company, "Acme").Key);
        Assert.NotEqual(EntityResolver.Resolve(NodeTypes.Skill, "Java").Key, EntityResolver.Resolve(NodeTypes.Skill, "JavaScript").Key);
        Assert.Equal("c++", EntityResolver.Resolve(NodeTypes.Skill, "C++").Key);
    }

    /// <summary>A company whose whole name is a suffix word keeps it (no empty key).</summary>
    [Fact]
    public void A_name_made_only_of_a_suffix_keeps_a_key()
    {
        Assert.Equal("co", EntityResolver.Resolve(NodeTypes.Company, "Co").Key);
    }

    /// <summary>Questions are normalized like names (accents, punctuation, case) so aliases can be found inside them.</summary>
    [Fact]
    public void Questions_are_normalized_like_names()
    {
        Assert.Equal("wo arbeitet man in munchen mit rust", EntityResolver.NormalizeText("Wo arbeitet man in München, mit Rust?"));
    }

    // --- page kinds ---

    /// <summary>Postings become Job nodes, company profiles become Company nodes, listings are not in the ontology.</summary>
    [Theory]
    [InlineData("https://www.arbeitnow.com/jobs/companies/acme/rust-dev-berlin-123", "Job")]
    [InlineData("https://weworkremotely.com/remote-jobs/acme-rust-dev", "Job")]
    [InlineData("https://weworkremotely.com/company/acme", "Company")]
    [InlineData("https://weworkremotely.com/categories/remote-back-end-programming-jobs", null)]
    [InlineData("https://www.arbeitnow.com/", null)]
    public void Page_kinds_follow_the_url(string url, string? expected) => Assert.Equal(expected, GraphPageKind.NodeTypeOf(url));

    // --- extraction job ---

    private static readonly Guid PageId = Guid.NewGuid();
    private const string JobUrl = "https://www.arbeitnow.com/jobs/companies/acme/rust-dev-berlin-123";

    private sealed class CannedLlm(string text) : FakeLlmClientBase
    {
        public override string Reply => text;
    }

    private sealed class Rig
    {
        public InMemoryChunks Chunks { get; } = new();
        public FakeGraph Graph { get; } = new();
        public ExtractGraphHandler Handler { get; }
        public Guid Version { get; } = Guid.NewGuid();
        public PageChunk Body { get; }
        public PageChunk Details { get; }
        public FakeLlmClientBase Llm { get; }
        public FakeEmbeddingClient Embeddings { get; } = new() { VectorLength = 1536 };

        public Rig(string llmReply, string url = JobUrl, bool linkEdges = true, double linkDistance = 0)
        {
            Llm = new CannedLlm(llmReply);
            var options = Microsoft.Extensions.Options.Options.Create(new AiOptions
            {
                ExtractionModel = "x",
                ChatModel = "c",
                ChunkSetting = "structure",
                EmbeddingModel = "e",
                ExcludedSites = ["remoteok"],
                Prices = { ["x"] = new ModelPrice(), ["e"] = new ModelPrice() },
                GraphLinkEdges = linkEdges,
                GraphLinkMaxDistance = linkDistance
            });
            var gateway = new AiGateway(Llm, Embeddings, new InMemoryAiCache(), new InMemoryAiUsage(), new AlwaysAllowLimiter(), options, TimeProvider.System, NullLogger<AiGateway>.Instance);
            Chunks.Sources[Version] = new ChunkSource(PageId, Version, 1, "arbeitnow", url, "Rust dev", [],
                new Dictionary<string, string> { ["company"] = "Acme GmbH" }, true);
            Details = PageChunk.Create(PageId, Version, 1, 0, "arbeitnow", url, "Rust dev > Details", "company: Acme GmbH", 5, "h0", "structure", DateTimeOffset.UtcNow);
            Body = PageChunk.Create(PageId, Version, 1, 1, "arbeitnow", url, "Rust dev > Role", ChunkText, 20, "h1", "structure", DateTimeOffset.UtcNow);
            Chunks.Chunks.AddRange([Details, Body]);
            Handler = new ExtractGraphHandler(Chunks, Graph, gateway, new EntityMerger(Graph, gateway, options, NullLogger<EntityMerger>.Instance), options, NullLogger<ExtractGraphHandler>.Instance);
        }
    }

    private static string GoodOutput => Output(
        new[] { new { @ref = "n1", type = "Skill", name = "Kubernetes" } },
        new[] { new { type = "REQUIRES_SKILL", source = "PAGE", target = "n1", props = new { kind = "required" }, span = "experience with Kubernetes" } });

    /// <summary>The company field maps to a POSTED_BY edge without a model, and model edges are stored with chunk, URL and span as evidence.</summary>
    [Fact]
    public async Task Extraction_maps_fields_directly_and_stores_model_edges_with_evidence()
    {
        var rig = new Rig(GoodOutput);

        await rig.Handler.HandleAsync(AiJob.Create(AiJobType.ExtractGraph, rig.Version), CancellationToken.None);

        var (_, edges, logs) = Assert.Single(rig.Graph.Applied);
        var posted = Assert.Single(edges, e => e.EdgeType == EdgeTypes.PostedBy);
        Assert.Equal((NodeTypes.Job, JobUrl.ToLowerInvariant()), (posted.Source.Type, posted.Source.Key));
        Assert.Equal("acme", posted.Target.Key);
        Assert.Equal(rig.Details.Id, posted.ChunkId);
        var skill = Assert.Single(edges, e => e.EdgeType == EdgeTypes.RequiresSkill);
        Assert.Equal(("kubernetes", rig.Body.Id, JobUrl, "experience with Kubernetes"), (skill.Target.Key, skill.ChunkId, skill.SourceUrl, skill.Span));
        Assert.Contains(logs, l => l.Status == "stored");
    }

    /// <summary>Invalid model output is logged as rejected and nothing from it is stored.</summary>
    [Fact]
    public async Task Invalid_model_output_is_rejected_and_logged_not_stored()
    {
        var rig = new Rig("not json at all");

        await rig.Handler.HandleAsync(AiJob.Create(AiJobType.ExtractGraph, rig.Version), CancellationToken.None);

        var (_, edges, logs) = Assert.Single(rig.Graph.Applied);
        Assert.Equal([EdgeTypes.PostedBy], edges.Select(e => e.EdgeType));
        Assert.Contains(logs, l => l.Status == "rejected" && l.Error!.StartsWith("invalid_json", StringComparison.Ordinal));
    }

    /// <summary>A listing page is recorded as skipped, so the reconciler does not retry it forever, and the model is not called.</summary>
    [Fact]
    public async Task A_page_kind_outside_the_ontology_is_skipped()
    {
        var rig = new Rig(GoodOutput, "https://weworkremotely.com/categories/remote-back-end-programming-jobs");

        await rig.Handler.HandleAsync(AiJob.Create(AiJobType.ExtractGraph, rig.Version), CancellationToken.None);

        var (_, edges, logs) = Assert.Single(rig.Graph.Applied);
        Assert.Empty(edges);
        Assert.Equal("skipped", Assert.Single(logs).Status);
        Assert.Equal(0, rig.Llm.Calls);
    }

    /// <summary>A superseded version is not extracted: its successor has its own job.</summary>
    [Fact]
    public async Task A_superseded_version_is_not_extracted()
    {
        var rig = new Rig(GoodOutput);
        rig.Chunks.Sources[rig.Version] = rig.Chunks.Sources[rig.Version] with { IsCurrentVersion = false };

        await rig.Handler.HandleAsync(AiJob.Create(AiJobType.ExtractGraph, rig.Version), CancellationToken.None);

        Assert.Empty(rig.Graph.Applied);
        Assert.Equal(0, rig.Llm.Calls);
    }

    /// <summary>The same chunk text is only sent to the model once: a second extraction of the same content is served from the cache.</summary>
    [Fact]
    public async Task Re_extraction_of_unchanged_content_hits_the_cache()
    {
        var rig = new Rig(GoodOutput);

        await rig.Handler.HandleAsync(AiJob.Create(AiJobType.ExtractGraph, rig.Version), CancellationToken.None);
        var callsAfterFirst = rig.Llm.Calls;
        await rig.Handler.HandleAsync(AiJob.Create(AiJobType.ExtractGraph, rig.Version), CancellationToken.None);

        Assert.Equal(2, callsAfterFirst); // the Details chunk and the body chunk
        Assert.Equal(callsAfterFirst, rig.Llm.Calls);
        Assert.Equal(2, rig.Graph.Applied.Count);
    }

    /// <summary>Chunking a page also queues graph extraction, and the reconciler queues extraction for versions that never got it.</summary>
    [Fact]
    public async Task The_reconciler_requeues_missing_graph_extraction()
    {
        var graph = new FakeGraph();
        var lost = Guid.NewGuid();
        graph.WithoutExtraction.Add(new UnindexedVersion(lost, "arbeitnow", JobUrl));
        var queue = new RecordingAiQueue();
        var opts = Microsoft.Extensions.Options.Options.Create(new AiOptions { ChunkSetting = "structure", ExcludedSites = ["remoteok"] });
        var catalog = new GraphCatalog();
        var handler = new ReconcileAiIndexHandler(new InMemoryChunks(), queue, graph, new InMemoryAiDeadLetters(), catalog, new AiIndexingPolicy(opts), opts, TimeProvider.System, NullLogger<ReconcileAiIndexHandler>.Instance);

        await handler.Handle(new ReconcileAiIndexCommand(), CancellationToken.None);

        Assert.Contains(queue.Published, j => j.Type == AiJobType.ExtractGraph && j.PageVersionId == lost);
    }

    private sealed class GraphCatalog : Scraper.Application.Sites.ISiteCatalog
    {
        public IReadOnlyList<Scraper.Application.Sites.SiteDefinition> All => [];
        public Scraper.Application.Sites.SiteDefinition? Find(string key) => null;
    }

    // --- graph answers ---

    private static (SubgraphDto Graph, Guid Job, Guid Skill, Guid Company) Fixture()
    {
        var job = Guid.NewGuid();
        var skill = Guid.NewGuid();
        var company = Guid.NewGuid();
        var chunk = Guid.NewGuid();
        return (new SubgraphDto(
            [new GraphNodeDto(skill, "Skill", "Rust", 0), new GraphNodeDto(job, "Job", "Rust dev", 1), new GraphNodeDto(company, "Company", "Acme", 2)],
            [
                new GraphEdgeDto(Guid.NewGuid(), job, skill, "REQUIRES_SKILL", "{\"kind\":\"required\"}", 1, [new GraphEvidenceDto(chunk, "https://a.test/job", "five years of Rust")]),
                new GraphEdgeDto(Guid.NewGuid(), job, company, "POSTED_BY", "{}", 2, [new GraphEvidenceDto(chunk, "https://a.test/job", "company: Acme")]),
                new GraphEdgeDto(Guid.NewGuid(), job, company, "LOCATED_IN", "{}", 2, [])
            ],
            [skill]), job, skill, company);
    }

    /// <summary>Each edge with evidence becomes one numbered, citable fact whose URL is the evidence page; edges without evidence are left out.</summary>
    [Fact]
    public void Graph_facts_are_numbered_sources_with_evidence_urls()
    {
        var (graph, _, _, _) = Fixture();

        var (sources, dtos) = GraphFacts.ToSources(graph);

        Assert.Equal(["S1", "S2"], sources.Select(s => s.Id));
        Assert.Equal("Job \"Rust dev\" -[REQUIRES_SKILL {\"kind\":\"required\"}]-> Skill \"Rust\"", sources[0].HeadingPath);
        Assert.Contains("Evidence: five years of Rust", sources[0].Text);
        Assert.All(dtos, d => Assert.Equal("https://a.test/job", d.Url));
    }

    private (AskHandler Handler, FakeGraph Graph, FakeLlmClientBase Llm) GraphAsk(string reply, int maxDepth = 2, double linkDistance = 0)
    {
        var graph = new FakeGraph();
        var llm = new CannedLlm(reply);
        var options = Microsoft.Extensions.Options.Options.Create(new AiOptions { EmbeddingModel = "e", ChatModel = "c", ChunkSetting = "structure", GraphLinkMaxDistance = linkDistance, GraphMaxDepth = maxDepth, GraphMaxFacts = 30 });
        var gateway = new AiGateway(llm, new FakeEmbeddingClient(), new InMemoryAiCache(), new InMemoryAiUsage(), new AlwaysAllowLimiter(), options, TimeProvider.System, NullLogger<AiGateway>.Instance);
        var search = new Scraper.Application.Features.Search.HybridSearchService(new FakeChunkSearch(), gateway, options, NullLogger<Scraper.Application.Features.Search.HybridSearchService>.Instance);
        return (new AskHandler(search, new Scraper.Application.Features.Search.Reranker(gateway, NullLogger<Scraper.Application.Features.Search.Reranker>.Instance), graph, options, gateway, NullLogger<AskHandler>.Instance), graph, llm);
    }

    /// <summary>Graph mode links the question to nodes, walks the configured number of hops, cites the evidence pages and returns the subgraph.</summary>
    [Fact]
    public async Task Graph_mode_answers_from_the_subgraph_and_returns_it()
    {
        var (sub, _, skill, _) = Fixture();
        var (handler, graph, _) = GraphAsk(JsonSerializer.Serialize(new
        {
            answerable = true,
            answer = "The Rust dev job requires Rust [S1] and is posted by Acme [S2].",
            citations = new[] { new { id = "S1", snippet = "five years of Rust" }, new { id = "S2", snippet = "company: Acme" } }
        }));
        graph.Seeds.Add(new GraphNodeHit(skill, "Skill", "Rust", 3));
        graph.Subgraph = sub;

        var result = await handler.Handle(new AskCommand("Which company posts a Rust job?", "graph", null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("which company posts a rust job", graph.LinkedQuestion);
        Assert.Equal(2, graph.TraversedDepth);
        Assert.Equal("graph", result.Value.Mode);
        Assert.True(result.Value.Answered);
        Assert.Equal(["https://a.test/job", "https://a.test/job"], result.Value.Citations.Select(c => c.Url));
        Assert.Equal(3, result.Value.Subgraph!.Nodes.Count);
    }

    /// <summary>The depth can be chosen per question and defaults to the configuration.</summary>
    [Fact]
    public async Task Graph_mode_depth_can_be_overridden_per_question()
    {
        var (sub, _, skill, _) = Fixture();
        var (handler, graph, _) = GraphAsk("{\"answerable\":false,\"answer\":\"\",\"citations\":[]}");
        graph.Seeds.Add(new GraphNodeHit(skill, "Skill", "Rust", 3));
        graph.Subgraph = sub;

        await handler.Handle(new AskCommand("Rust?", "graph", null, 3), CancellationToken.None);

        Assert.Equal(3, graph.TraversedDepth);
    }

    /// <summary>When no entity of the question is in the graph the system refuses without calling the model.</summary>
    [Fact]
    public async Task Graph_mode_refuses_when_no_entity_is_found()
    {
        var (handler, _, llm) = GraphAsk("{}");

        var result = await handler.Handle(new AskCommand("What is the average rent in Berlin?", "graph", null), CancellationToken.None);

        Assert.False(result.Value.Answered);
        Assert.Equal("graph:no-entity-found", result.Value.Stats.Retrieval);
        Assert.Equal(0, llm.Calls);
    }

    /// <summary>The ask validator rejects an unknown mode and an out-of-range depth.</summary>
    [Fact]
    public void The_ask_validator_checks_mode_and_depth()
    {
        var validator = new AskValidator();

        Assert.True(validator.Validate(new AskCommand("What is it?", "graph", null, 2)).IsValid);
        Assert.False(validator.Validate(new AskCommand("What is it?", "hybrid", null)).IsValid);
        Assert.False(validator.Validate(new AskCommand("What is it?", "graph", null, 9)).IsValid);
    }

    // --- link edges (bonus) ---

    /// <summary>The model may not create LINKS_TO edges: they come only from the crawler's link table.</summary>
    [Fact]
    public void The_model_cannot_produce_link_edges()
    {
        var json = Output(new[] { new { @ref = "n1", type = "Company", name = "Acme" } },
            new[] { new { type = "LINKS_TO", source = "PAGE", target = "n1", span = "five years of Rust" } });

        var result = OntologyValidator.Validate(json, Page, ChunkText);

        Assert.Empty(result.Edges);
        Assert.Equal("link_edges_are_not_model_output", Assert.Single(result.Rejections).Reason);
    }

    private static ChunkSource LinkSource(string url, params (string Url, string Text)[] links) =>
        new(PageId, Guid.NewGuid(), 1, "weworkremotely", url, "Title", [], new Dictionary<string, string>(), true,
            links.Select(l => new ExtractedLink(l.Url, l.Text)).ToList());

    /// <summary>A posting gets LINKS_TO edges to the company profiles it links to; links to other kinds of pages are ignored; duplicates count once.</summary>
    [Fact]
    public void A_job_links_to_company_profiles_only()
    {
        var chunk = PageChunk.Create(PageId, Guid.NewGuid(), 1, 0, "weworkremotely", "u", "p", "t", 1, "h", "structure", DateTimeOffset.UtcNow);
        var source = LinkSource("https://weworkremotely.com/remote-jobs/acme-rust-dev",
            ("https://weworkremotely.com/company/acme-inc", "Acme"), ("https://weworkremotely.com/company/acme-inc", "Acme again"),
            ("https://weworkremotely.com/categories/remote-back-end-programming-jobs", "Back-End"), ("https://weworkremotely.com/remote-jobs/other-job", "Other"));
        var page = new ResolvedEntity(NodeTypes.Job, "https://weworkremotely.com/remote-jobs/acme-rust-dev", "Rust dev", "exact");

        var edges = LinkEdges.Build(source, NodeTypes.Job, page, chunk).ToList();

        var edge = Assert.Single(edges);
        Assert.Equal((EdgeTypes.LinksTo, NodeTypes.Company, "acme"), (edge.EdgeType, edge.Target.Type, edge.Target.Key));
        Assert.Equal(chunk.Id, edge.ChunkId);
        Assert.Equal("link: https://weworkremotely.com/company/acme-inc", edge.Span);
    }

    /// <summary>A company profile gets LINKS_TO edges to the postings it lists, and not to itself.</summary>
    [Fact]
    public void A_company_links_to_its_postings()
    {
        var chunk = PageChunk.Create(PageId, Guid.NewGuid(), 1, 0, "weworkremotely", "u", "p", "t", 1, "h", "structure", DateTimeOffset.UtcNow);
        var source = LinkSource("https://weworkremotely.com/company/acme",
            ("https://weworkremotely.com/remote-jobs/acme-rust-dev", "Rust dev"), ("https://weworkremotely.com/company/acme", "self"));
        var page = EntityResolver.Resolve(NodeTypes.Company, "Acme");

        var edge = Assert.Single(LinkEdges.Build(source, NodeTypes.Company, page, chunk));

        Assert.Equal((NodeTypes.Job, "Rust dev"), (edge.Target.Type, edge.Target.Display));
    }

    /// <summary>The link edges are part of what extraction stores when the option is on, and absent when it is off (for the with/without comparison).</summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task Extraction_stores_link_edges_only_when_enabled(bool enabled, int expected)
    {
        var rig = new Rig(GoodOutput, "https://weworkremotely.com/remote-jobs/acme-rust-dev", enabled);
        rig.Chunks.Sources[rig.Version] = rig.Chunks.Sources[rig.Version] with { Links = [new ExtractedLink("https://weworkremotely.com/company/acme", "Acme")] };

        await rig.Handler.HandleAsync(AiJob.Create(AiJobType.ExtractGraph, rig.Version), CancellationToken.None);

        Assert.Equal(expected, rig.Graph.Applied[0].Edges.Count(e => e.EdgeType == EdgeTypes.LinksTo));
    }

    // --- node embeddings ---

    /// <summary>New nodes are embedded after extraction (once), through the gateway, so questions can be linked by meaning.</summary>
    [Fact]
    public async Task New_graph_nodes_are_embedded_after_extraction()
    {
        var rig = new Rig(GoodOutput, linkDistance: 0.4);
        var node = Guid.NewGuid();
        rig.Graph.NodesToEmbed.Add(new GraphNodeToEmbed(node, "Skill", "Kubernetes"));

        await rig.Handler.HandleAsync(AiJob.Create(AiJobType.ExtractGraph, rig.Version), CancellationToken.None);

        var stored = Assert.Single(rig.Graph.StoredEmbeddings);
        Assert.Equal(node, stored.NodeId);
        Assert.Equal(1536, stored.Vector.Length);
        Assert.Equal(["Skill: Kubernetes"], Assert.Single(rig.Embeddings.Calls));
    }

    /// <summary>When no node name occurs in the question, graph mode links it by embedding distance and says so.</summary>
    [Fact]
    public async Task Graph_mode_falls_back_to_embedding_linking()
    {
        var (sub, _, skill, _) = Fixture();
        var (handler, graph, _) = GraphAsk("{\"answerable\":false,\"answer\":\"\",\"citations\":[]}", linkDistance: 0.4);
        graph.VectorLinked.Add(new GraphNodeHit(skill, "Skill", "Rust", 3));
        graph.Subgraph = sub;

        var result = await handler.Handle(new AskCommand("Which postings want a systems language?", "graph", null), CancellationToken.None);

        Assert.NotNull(graph.LinkedVector);
        Assert.Equal("graph:1-embedding", result.Value.Stats.Retrieval);
    }

    // --- approved ontology: Seniority, nice_to_have, PART_OF, strict schema, last-resort merge ---

    /// <summary>A seniority node and a nice_to_have skill from the model are stored with their properties; PART_OF links two skills.</summary>
    [Fact]
    public void Seniority_nice_to_have_and_part_of_are_accepted()
    {
        var json = Output(
            new object[] { new { @ref = "n1", type = "Seniority", name = "Senior" }, new { @ref = "n2", type = "Skill", name = "Next.js" }, new { @ref = "n3", type = "Skill", name = "React" } },
            new object[]
            {
                new { type = "HAS_SENIORITY", source = "PAGE", target = "n1", span = "five years of Rust" },
                new { type = "REQUIRES_SKILL", source = "PAGE", target = "n2", props = new { kind = "nice_to_have", remote = (bool?)null }, span = "experience with Kubernetes" },
                new { type = "PART_OF", source = "n2", target = "n3", span = "Kubernetes" }
            });

        var result = OntologyValidator.Validate(json, Page, ChunkText);

        Assert.Equal(3, result.Edges.Count);
        Assert.Equal("{\"kind\":\"nice_to_have\"}", result.Edges[1].PropertiesJson);
        Assert.Empty(result.Rejections);
    }

    /// <summary>The old preferred value and the removed HQ_IN edge are no longer part of the ontology.</summary>
    [Fact]
    public void Removed_values_and_edge_types_are_rejected_or_dropped()
    {
        var json = Output(
            new object[] { new { @ref = "n1", type = "Skill", name = "Rust" }, new { @ref = "n2", type = "Location", name = "Berlin" } },
            new object[]
            {
                new { type = "REQUIRES_SKILL", source = "PAGE", target = "n1", props = new { kind = "preferred" }, span = "five years of Rust" },
                new { type = "HQ_IN", source = "PAGE", target = "n2", span = "Based in Berlin" }
            });

        var result = OntologyValidator.Validate(json, Page, ChunkText);

        Assert.Equal("{}", Assert.Single(result.Edges).PropertiesJson);
        Assert.Equal("unknown_edge_type", Assert.Single(result.Rejections).Reason);
    }

    /// <summary>The structured-output schema is strict and built from the ontology: only its node and edge types, every field required, nothing extra.</summary>
    [Fact]
    public void The_strict_schema_is_limited_to_the_ontology()
    {
        using var doc = JsonDocument.Parse(ExtractionSchema.Build());
        var root = doc.RootElement;
        var nodeTypes = root.GetProperty("properties").GetProperty("nodes").GetProperty("items").GetProperty("properties").GetProperty("type").GetProperty("enum").EnumerateArray().Select(e => e.GetString()).ToList();
        var edge = root.GetProperty("properties").GetProperty("edges").GetProperty("items");
        var edgeTypes = edge.GetProperty("properties").GetProperty("type").GetProperty("enum").EnumerateArray().Select(e => e.GetString()).ToList();

        Assert.Equal(["Company", "Skill", "Location", "Category", "Seniority"], nodeTypes);
        Assert.Equal(["POSTED_BY", "REQUIRES_SKILL", "LOCATED_IN", "IN_CATEGORY", "HAS_SENIORITY", "PART_OF", "HAS_SALARY"], edgeTypes);
        Assert.DoesNotContain("LINKS_TO", edgeTypes);
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        Assert.False(edge.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(5, edge.GetProperty("required").GetArrayLength());
        Assert.Contains("nice_to_have", edge.GetProperty("properties").GetProperty("props").GetProperty("properties").GetProperty("kind").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
    }

    /// <summary>Extraction sends the strict schema with every model call.</summary>
    [Fact]
    public async Task Extraction_requests_structured_output()
    {
        var rig = new Rig(GoodOutput);

        await rig.Handler.HandleAsync(AiJob.Create(AiJobType.ExtractGraph, rig.Version), CancellationToken.None);

        Assert.Equal(ExtractionSchema.Build(), rig.Llm.LastRequest!.JsonSchema);
        Assert.Equal("extract.v5", rig.Llm.LastRequest.PromptVersion);
    }

    /// <summary>Seniority spellings collapse by alias (Sr and Senior are one level); candidates for the model check are only strict word-subsets.</summary>
    [Fact]
    public void Seniority_aliases_and_merge_candidates()
    {
        Assert.Equal("senior", EntityResolver.Resolve(NodeTypes.Seniority, "Sr").Key);
        Assert.Equal("junior", EntityResolver.Resolve(NodeTypes.Seniority, "Entry-level").Key);
        Assert.True(EntityResolver.IsMergeCandidate("stripe", "stripe payments"));
        Assert.False(EntityResolver.IsMergeCandidate("java", "javascript"));
        Assert.False(EntityResolver.IsMergeCandidate("acme", "acme"));
        Assert.False(EntityResolver.IsMergeCandidate("go", "go lang"));
    }

    private static (EntityMerger Merger, FakeGraph Graph, FakeLlmClientBase Llm) Merging(string reply, bool enabled = true)
    {
        var graph = new FakeGraph();
        var llm = new CannedLlm(reply);
        var options = Microsoft.Extensions.Options.Options.Create(new AiOptions { EmbeddingModel = "e", ChatModel = "c", JudgeModel = "j", Prices = { ["j"] = new ModelPrice() }, EntityMergeLlm = enabled });
        var gateway = new AiGateway(llm, new FakeEmbeddingClient(), new InMemoryAiCache(), new InMemoryAiUsage(), new AlwaysAllowLimiter(), options, TimeProvider.System, NullLogger<AiGateway>.Instance);
        return (new EntityMerger(graph, gateway, options, NullLogger<EntityMerger>.Instance), graph, llm);
    }

    /// <summary>A confident "same" from the model merges the new name into the existing node, with rule llm so the review table shows it.</summary>
    [Fact]
    public async Task A_confident_same_merges_into_the_candidate()
    {
        var (merger, graph, llm) = Merging("{\"same\":true,\"candidate\":1,\"reason\":\"same employer\"}");
        graph.Candidates.Add(new GraphNodeCandidate("stripe payments", "Stripe Payments"));

        var result = await merger.ResolveAsync(EntityResolver.Resolve(NodeTypes.Company, "Stripe"), null, CancellationToken.None);

        Assert.Equal(("stripe payments", EntityResolver.RuleLlm, "Stripe"), (result.Key, result.Rule, result.Display));
        Assert.Equal(1, llm.Calls);
    }

    /// <summary>Doubt keeps entities apart: not-same, an invalid candidate number, bad JSON, a disabled option, a rule-merged name and an existing node all mean no merge.</summary>
    [Fact]
    public async Task Any_doubt_keeps_entities_apart()
    {
        var company = EntityResolver.Resolve(NodeTypes.Company, "Stripe");
        foreach (var reply in new[] { "{\"same\":false,\"candidate\":null,\"reason\":\"x\"}", "{\"same\":true,\"candidate\":7,\"reason\":\"x\"}", "{\"same\":\"yes\",\"candidate\":1}", "not json" })
        {
            var (merger, graph, _) = Merging(reply);
            graph.Candidates.Add(new GraphNodeCandidate("stripe payments", "Stripe Payments"));
            Assert.Equal("stripe", (await merger.ResolveAsync(company, null, CancellationToken.None)).Key);
        }

        var (off, offGraph, offLlm) = Merging("{\"same\":true,\"candidate\":1}", enabled: false);
        offGraph.Candidates.Add(new GraphNodeCandidate("stripe payments", "Stripe Payments"));
        Assert.Equal("stripe", (await off.ResolveAsync(company, null, CancellationToken.None)).Key);

        var (on, onGraph, onLlm) = Merging("{\"same\":true,\"candidate\":1}");
        onGraph.Candidates.Add(new GraphNodeCandidate("stripe", "Stripe")); // already a node: nothing to decide
        await on.ResolveAsync(company, null, CancellationToken.None);
        await on.ResolveAsync(EntityResolver.Resolve(NodeTypes.Skill, "k8s"), null, CancellationToken.None); // alias rule already decided it

        Assert.Equal(0, offLlm.Calls + onLlm.Calls);
    }

    // --- company pages skipped; span comparison ---

    private const string CompanyUrl = "https://weworkremotely.com/company/acme";
    private static readonly ProposedNode CompanyPage = new(NodeTypes.Company, "Acme");
    private const string HqText = "Acme is headquartered in Berlin. We have 41 open jobs. Pay: 50.000 - 60.000 EUR per year.";

    private static string HqEdge(string source = "PAGE", string target = "n1", string span = "headquartered in Berlin", string type = "LOCATED_IN") =>
        Output(new[] { new { @ref = "n1", type = "Location", name = "Berlin" } }, new[] { new { type, source, target, props = new { remote = (bool?)null }, span } });

    /// <summary>A company profile page may yield exactly one edge: Company -LOCATED_IN-> Location (headquarters), with a verbatim quote.</summary>
    [Fact]
    public void A_company_page_yields_its_headquarters_with_a_verbatim_quote()
    {
        var result = OntologyValidator.Validate(HqEdge(), CompanyPage, HqText);

        Assert.Empty(result.Rejections);
        var edge = Assert.Single(result.Edges);
        Assert.Equal((NodeTypes.Company, "Location", "LOCATED_IN"), (edge.Source.Type, edge.Target.Type, edge.EdgeType));
    }

    /// <summary>On a company page everything else is rejected: job counts, skills, categories, a location edge from another node, and a headquarters quote that is not in the text.</summary>
    [Fact]
    public void A_company_page_yields_nothing_but_the_headquarters()
    {
        var other = Output(
            new[] { new { @ref = "n1", type = "Skill", name = "Rust" }, new { @ref = "n2", type = "Location", name = "Berlin" }, new { @ref = "n3", type = "Company", name = "Other Inc" } },
            new[]
            {
                new { type = "REQUIRES_SKILL", source = "PAGE", target = "n1", props = new { remote = (bool?)null }, span = "We have 41 open jobs" },
                new { type = "LOCATED_IN", source = "n3", target = "n2", props = new { remote = (bool?)null }, span = "headquartered in Berlin" },
                new { type = "LOCATED_IN", source = "PAGE", target = "n2", props = new { remote = (bool?)null }, span = "headquartered in Paris" }
            });

        var result = OntologyValidator.Validate(other, CompanyPage, HqText);

        Assert.Empty(result.Edges);
        Assert.Equal(3, result.Rejections.Count);
        Assert.Contains(result.Rejections, r => r.Reason == "company_page_edge_not_allowed");
    }

    /// <summary>A company-to-location edge is only for company pages: on a job page the model may not state a company's location.</summary>
    [Fact]
    public void A_job_page_cannot_state_a_company_location()
    {
        var json = Output(
            new[] { new { @ref = "n1", type = "Company", name = "Acme" }, new { @ref = "n2", type = "Location", name = "Berlin" } },
            new[] { new { type = "LOCATED_IN", source = "n1", target = "n2", props = new { remote = (bool?)null }, span = "Based in Berlin" } });

        var result = OntologyValidator.Validate(json, Page, ChunkText);

        Assert.Empty(result.Edges);
        Assert.Equal("company_location_only_on_company_pages", Assert.Single(result.Rejections).Reason);
    }

    private const string SalaryText = "Salary: 50.000 - 60.000 EUR per year. Or $200k - $325k.";

    private static string SalaryEdge(object props, string span) =>
        Output(Array.Empty<object>(), new[] { new { type = "HAS_SALARY", source = "PAGE", target = "PAGE", props, span } });

    /// <summary>A salary is stored as a property of the Job (min, max, currency, period) when its quote contains the amounts; "200k" shows 200000.</summary>
    [Theory]
    [InlineData("50.000 - 60.000 EUR per year", 50000, 60000, "eur", "year", "{\"currency\":\"EUR\",\"max\":60000,\"min\":50000,\"period\":\"year\"}")]
    [InlineData("$200k - $325k", 200000, 325000, "USD", null, "{\"currency\":\"USD\",\"max\":325000,\"min\":200000}")]
    public void A_salary_with_a_matching_quote_is_stored(string span, int min, int max, string currency, string? period, string expected)
    {
        var result = OntologyValidator.Validate(SalaryEdge(new { min, max, currency, period }, span), Page, SalaryText);

        Assert.Empty(result.Rejections);
        Assert.Equal(expected, Assert.Single(result.Edges).PropertiesJson);
    }

    /// <summary>A salary is rejected when the amount is not in the quote, the quote is not in the text, min is above max, no amount is given, or the amount is absurd.</summary>
    [Theory]
    [InlineData(70000, 80000, "50.000 - 60.000 EUR per year", "salary_not_in_span")]
    [InlineData(50000, 60000, "50.000 - 60.000 EUR per month", "span_not_in_chunk")]
    [InlineData(60000, 50000, "50.000 - 60.000 EUR per year", "salary_invalid")]
    [InlineData(0, 0, "50.000 - 60.000 EUR per year", "salary_invalid")]
    [InlineData(50000, 99999999, "50.000 - 60.000 EUR per year", "salary_invalid")]
    public void A_salary_without_proof_is_rejected(int min, int max, string span, string reason)
    {
        var result = OntologyValidator.Validate(SalaryEdge(new { min, max, currency = "EUR", period = "year" }, span), Page, SalaryText);

        Assert.Empty(result.Edges);
        Assert.Equal(reason, Assert.Single(result.Rejections).Reason);
    }

    /// <summary>A salary needs at least one amount.</summary>
    [Fact]
    public void A_salary_without_any_amount_is_rejected()
    {
        var result = OntologyValidator.Validate(SalaryEdge(new { min = (int?)null, max = (int?)null, currency = "EUR", period = "year" }, "50.000 - 60.000 EUR per year"), Page, SalaryText);

        Assert.Equal("salary_invalid", Assert.Single(result.Rejections).Reason);
    }

    /// <summary>A salary belongs to the page itself: from or to any other node it is rejected.</summary>
    [Fact]
    public void A_salary_edge_must_run_from_the_page_to_the_page()
    {
        var json = Output(
            new[] { new { @ref = "n1", type = "Skill", name = "Rust" } },
            new[] { new { type = "HAS_SALARY", source = "PAGE", target = "n1", props = new { min = 50000, max = 60000, currency = "EUR", period = "year" }, span = "50.000 - 60.000 EUR per year" } });

        var result = OntologyValidator.Validate(json, Page, SalaryText);

        Assert.Equal("endpoint_types_not_allowed", Assert.Single(result.Rejections).Reason);
    }

    private static string SeniorityEdge(string name) =>
        Output(new[] { new { @ref = "n1", type = "Seniority", name } }, new[] { new { type = "HAS_SENIORITY", source = "PAGE", target = "n1", span = "five years of Rust" } });

    /// <summary>The seniority vocabulary is closed: Junior, Mid, Senior, Lead, and the alias table's spellings of them (sr, entry level, principal) are accepted.</summary>
    [Theory]
    [InlineData("Junior")]
    [InlineData("Mid")]
    [InlineData("Senior")]
    [InlineData("LEAD")]
    [InlineData("Sr")]
    [InlineData("Entry level")]
    [InlineData("Principal")]
    public void Seniority_names_of_the_closed_vocabulary_are_accepted(string name) =>
        Assert.Single(OntologyValidator.Validate(SeniorityEdge(name), Page, ChunkText).Edges);

    /// <summary>Anything else is not a level and is rejected with its own reason: job titles, departments, "Manager", "Director", "Founding".</summary>
    [Theory]
    [InlineData("Manager")]
    [InlineData("Director")]
    [InlineData("Founding")]
    [InlineData("Creative Strategist")]
    [InlineData("Commercial")]
    public void Seniority_names_outside_the_vocabulary_are_rejected(string name)
    {
        var result = OntologyValidator.Validate(SeniorityEdge(name), Page, ChunkText);

        Assert.Empty(result.Edges);
        Assert.Equal("seniority_not_in_vocabulary", Assert.Single(result.Rejections).Reason);
    }

    /// <summary>A company profile is read by the model for its headquarters only: a Location edge is stored, a skill edge is rejected, and the page is no longer skipped.</summary>
    [Fact]
    public async Task A_company_profile_is_extracted_for_its_headquarters_only()
    {
        var reply = Output(
            new[] { new { @ref = "n1", type = "Location", name = "Berlin" }, new { @ref = "n2", type = "Skill", name = "Rust" } },
            new[]
            {
                new { type = "LOCATED_IN", source = "PAGE", target = "n1", props = new { remote = (bool?)null }, span = "Based in Berlin" },
                new { type = "REQUIRES_SKILL", source = "PAGE", target = "n2", props = new { remote = (bool?)null }, span = "five years of Rust" }
            });
        var rig = new Rig(reply, CompanyUrl);

        await rig.Handler.HandleAsync(AiJob.Create(AiJobType.ExtractGraph, rig.Version), CancellationToken.None);

        var (_, edges, logs) = Assert.Single(rig.Graph.Applied);
        Assert.True(rig.Llm.Calls > 0);
        var hq = Assert.Single(edges, e => e.EdgeType == EdgeTypes.LocatedIn);
        Assert.Equal((NodeTypes.Company, NodeTypes.Location), (hq.Source.Type, hq.Target.Type));
        Assert.DoesNotContain(edges, e => e.EdgeType == EdgeTypes.RequiresSkill);
        Assert.Contains(logs, l => l.Status == "rejected" && l.Error!.StartsWith("endpoint_types_not_allowed", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, l => l.Status == "skipped");
    }

    /// <summary>The graph's facts show a salary as one readable fact with its quote, not as a Job-to-Job link.</summary>
    [Fact]
    public void A_salary_edge_becomes_a_readable_fact()
    {
        var job = Guid.NewGuid();
        var chunk = Guid.NewGuid();
        var sub = new SubgraphDto(
            [new GraphNodeDto(job, "Job", "Rust dev", 0)],
            [new GraphEdgeDto(Guid.NewGuid(), job, job, "HAS_SALARY", "{\"currency\":\"EUR\",\"max\":60000,\"min\":50000,\"period\":\"year\"}", 1, [new GraphEvidenceDto(chunk, "https://a.test/job", "50.000 - 60.000 EUR per year")])],
            [job]);

        var (sources, _) = GraphFacts.ToSources(sub);

        var fact = Assert.Single(sources);
        Assert.Contains("salary 50000 - 60000 EUR per year", fact.Text);
        Assert.Contains("50.000 - 60.000 EUR per year", fact.Text);
    }

    private static int AcceptedEdges(string span, string chunk = ChunkText) =>
        OntologyValidator.Validate(
            Output(new[] { new { @ref = "n1", type = "Skill", name = "Rust" } }, new[] { new { type = "REQUIRES_SKILL", source = "PAGE", target = "n1", span } }),
            Page, chunk).Edges.Count;

    /// <summary>A span is accepted when it matches the chunk after normalizing whitespace and letter case only.</summary>
    [Theory]
    [InlineData("five years of Rust")]
    [InlineData("FIVE YEARS OF RUST")]
    [InlineData("five   years\nof\tRust")]
    [InlineData("  five years of Rust  ")]
    public void A_span_matches_after_whitespace_and_case_normalization(string span) => Assert.Equal(1, AcceptedEdges(span));

    /// <summary>No fuzzy matching: a different word, changed punctuation, a paraphrase, a quote from the page title or an empty span are all rejected.</summary>
    [Theory]
    [InlineData("five years of Go")]
    [InlineData("five years, of Rust")]
    [InlineData("five years working with Rust")]
    [InlineData("Senior Rust Engineer")]
    [InlineData("Rust and Kubernetes experience")]
    [InlineData("")]
    public void Spans_that_are_not_in_the_chunk_even_loosely_are_rejected(string span)
    {
        var result = OntologyValidator.Validate(
            Output(new[] { new { @ref = "n1", type = "Skill", name = "Rust" } }, new[] { new { type = "REQUIRES_SKILL", source = "PAGE", target = "n1", span } }),
            Page, ChunkText);

        Assert.Empty(result.Edges);
        Assert.Equal("span_not_in_chunk", Assert.Single(result.Rejections).Reason);
    }

    // --- fair share of the fact budget between seeds ---

    private static List<SeedEdge> Edges(Guid seed, int count, int firstDepth = 1) =>
        Enumerable.Range(1, count).Select(i => new SeedEdge(seed, Guid.NewGuid(), firstDepth, i)).ToList();

    /// <summary>A hub seed with hundreds of edges does not push the edges of a specific seed out of the budget: each seed gets an equal share.</summary>
    [Fact]
    public void A_hub_seed_does_not_use_the_whole_fact_budget()
    {
        var hub = Edges(Guid.NewGuid(), 200);
        var specific = Edges(Guid.NewGuid(), 4);

        var picked = GraphRanking.FairShare(hub.Concat(specific), 10);

        Assert.Equal(10, picked.Count);
        Assert.Equal(4, picked.Count(p => specific.Any(e => e.EdgeId == p.EdgeId)));
        Assert.Equal(6, picked.Count(p => hub.Any(e => e.EdgeId == p.EdgeId)));
    }

    /// <summary>With one seed the order is the old one: nearest edges first, up to the budget.</summary>
    [Fact]
    public void A_single_seed_keeps_nearest_edges_first()
    {
        var seed = Guid.NewGuid();
        var near = new SeedEdge(seed, Guid.NewGuid(), 1, 1);
        var mid = new SeedEdge(seed, Guid.NewGuid(), 1, 2);
        var far = new SeedEdge(seed, Guid.NewGuid(), 2, 3);

        var picked = GraphRanking.FairShare([far, mid, near], 2);

        Assert.Equal([near.EdgeId, mid.EdgeId], picked.Select(p => p.EdgeId));
    }

    /// <summary>An edge reached from two seeds is returned once, with its smallest depth.</summary>
    [Fact]
    public void An_edge_reached_from_two_seeds_is_returned_once()
    {
        var shared = Guid.NewGuid();
        var a = new SeedEdge(Guid.NewGuid(), shared, 2, 3);
        var b = new SeedEdge(Guid.NewGuid(), shared, 1, 1);

        var picked = GraphRanking.FairShare([a, b], 10);

        var only = Assert.Single(picked);
        Assert.Equal(shared, only.EdgeId);
        Assert.Equal(1, only.Depth);
    }

    /// <summary>A zero budget returns nothing, and no edges returns nothing.</summary>
    [Fact]
    public void An_empty_budget_or_no_edges_returns_nothing()
    {
        Assert.Empty(GraphRanking.FairShare(Edges(Guid.NewGuid(), 3), 0));
        Assert.Empty(GraphRanking.FairShare([], 5));
    }

    // --- typo-tolerant linking ---

    /// <summary>A misspelt skill name in a question still finds the node (one edit away), while unrelated words and short names do not match.</summary>
    [Fact]
    public void Alias_matcher_finds_a_misspelt_name_but_not_unrelated_words()
    {
        var kube = Guid.NewGuid();
        var react = Guid.NewGuid();
        var go = Guid.NewGuid();
        var aliases = new[] { (kube, "kubernetes"), (react, "react"), (go, "go") };

        Assert.Equal([kube], AliasMatcher.Match("who needs kubernets", aliases));
        Assert.Equal([kube], AliasMatcher.Match("kubernetess experience", aliases));
        Assert.Empty(AliasMatcher.Match("who needs docker", aliases));
        Assert.Empty(AliasMatcher.Match("who knows gp", aliases)); // names under five characters are never fuzzy-matched
    }

    /// <summary>Two names that differ by more than the allowed edits do not match, and a multi-word alias is matched across words.</summary>
    [Fact]
    public void Alias_matcher_respects_the_edit_limit_and_multi_word_names()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var aliases = new[] { (a, "senior site reliability engineer"), (b, "python") };

        Assert.Equal([a], AliasMatcher.Match("a senior site reliabilty engineer role", aliases));
        Assert.Empty(AliasMatcher.Match("pytorch", aliases));
    }

    // --- vector map ---

    /// <summary>PCA puts points that differ along one direction far apart on the first axis, and reports that this axis explains almost all the variation.</summary>
    [Fact]
    public void Pca_separates_two_clusters_on_the_first_axis()
    {
        var rows = new List<float[]>();
        for (var i = 0; i < 10; i++)
        {
            rows.Add([10 + i * 0.01f, 0, 0, i * 0.001f]);
            rows.Add([-10 - i * 0.01f, 0, 0, -i * 0.001f]);
        }

        var (x, _, ex, _) = Scraper.Domain.Documents.Pca.Project2D(rows);

        Assert.True(ex > 0.99);
        Assert.True(Math.Abs(x[0] - x[1]) > 15);
        Assert.Equal(Math.Sign(x[0]), Math.Sign(x[2]));
        Assert.NotEqual(Math.Sign(x[0]), Math.Sign(x[1]));
    }

    /// <summary>No rows (or identical rows) give an empty or flat result instead of failing.</summary>
    [Fact]
    public void Pca_handles_empty_and_identical_input()
    {
        Assert.Empty(Scraper.Domain.Documents.Pca.Project2D([]).X);
        var flat = Scraper.Domain.Documents.Pca.Project2D([new float[] { 1, 2 }, new float[] { 1, 2 }]);
        Assert.All(flat.X, v => Assert.Equal(0, v));
        Assert.Equal(0, flat.ExplainedX);
    }
}
