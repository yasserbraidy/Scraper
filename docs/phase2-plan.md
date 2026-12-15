# Phase 2 plan: RAG and GraphRAG

Status: **draft, waiting for approval. No code has been changed.** Source of the requirements:
`docs/Distributed Web Scraper — Phase 2 RAG and GraphRAG.pdf` (11 pages). Track: **Track 1, GraphRAG** (Part C max 30; Track 2 is
capped at 15, so Track 1 is the only way past 85).

Legend: **[A]** Part A RAG core (required, 25) · **[B]** Part B evaluation (required, 15) · **[C1]** Track 1 only (30) ·
**[API/UI]** API and UI points (10) · **[ENG]** engineering (5: queued jobs, retries, caching, cost) · **[REP]** report and video (15) ·
**[BONUS]** re-ranking (4, any track) or link-table edges (4, Track 1 only).

Everything below follows `CLAUDE.md`: one swappable `ILlmClient` / `IEmbeddingClient` with an OpenAI implementation, all model work as
queued worker jobs, content-hash cache, cost recorded per call, model names in configuration, `OPENAI_API_KEY` from the environment only,
one commit per finished stage after `dotnet build` and `dotnet test`.

## 0. Starting point (what Phase 1 gives us)

| Phase 1 asset | Used for |
|---|---|
| `PageVersion.Blocks` (jsonb, typed `ContentBlock`: heading, paragraph, list, table, code, quote) | structure-aware chunking: not a flat string, so no Phase 1 fix is needed for "flat text". `PlainText` stays for the keyword index |
| `PageVersion.Fields` (jsonb, selector-extracted: company, category, jobType, region, ...) | Track 1 reuses these instead of asking the LLM (Job/Company/Location/Category nodes) |
| `PageVersion.SearchVector` (`tsvector`, GIN, title weight A, text weight B) and `SearchAsync` in `DocumentReadRepository` | the keyword half of hybrid retrieval |
| `Page` / `PageVersion` (`CurrentVersionId`, `VersionNo`, `ContentHash`, versioned, never deleted) | re-indexing trigger, chunk provenance (document, version, URL), cache key |
| `PageLink` table | bonus: link-table edges |
| RabbitMQ topology (`Topology`: per-site queues, delay tiers 1 s..600 s, DLQ), `JobFailurePolicy`, `BackoffPolicy`, `CrawlJobProcessor` | reused for AI jobs |
| Redis token bucket (`IDomainRateLimiter`) | reused to rate-limit the model provider |
| Worker host (`CrawlConsumerService`, `MaintenanceService`), MediatR pipeline, `IUnitOfWork`, repositories, `ToActionResult` | new consumer, new handlers |

Phase 1 gaps to check while building (noted in the report): (a) table rows must stay whole in a chunk (`ContentBlock.Rows`
are intact, good); (b) `PageVersion.Blocks` of listing pages are huge and change on every crawl (README, known limitations):
exclude listing pages from embedding, index job-detail pages only (see risks).

## 1. Stage 1: pgvector image, migrations, AI abstractions, job types  [A][ENG]

**Changed**
- `docker-compose.yml`: `postgres` image `postgres:17-alpine` -> `pgvector/pgvector:pg17` (same data dir layout; the existing `pgdata` volume is
  compatible, `CREATE EXTENSION` runs in a migration). Add `Ai__*` settings and `OPENAI_API_KEY: ${OPENAI_API_KEY:-}` to `x-app-env` (value comes from the
  shell environment, not from `.env`). CI starts the stack through compose, so it picks up the new image with no workflow change.
- `.env.example`: placeholders for non-secret AI settings only (model names, chunk sizes). No key.
- `src/Scraper.Infrastructure/Scraper.Infrastructure.csproj`: add `Pgvector.EntityFrameworkCore`.
- `src/Scraper.Infrastructure/Persistence/AppDbContext.cs`: map the new tables, `UseVector()`.
- `src/Scraper.Infrastructure/DependencyInjection.cs`: register AI services, options, new consumer.
- `src/Scraper.Infrastructure/Options.cs`: `AiOptions` (`Provider`, `EmbeddingModel`, `EmbeddingDimensions`, `ChatModel`, `ExtractionModel`, `JudgeModel`,
  per-model `PricePer1MInput/Output`, `MaxChunkTokens`, `ChunkOverlap`, `RequestsPerMinute`, `MaxAttempts`).
- `src/Scraper.Infrastructure/Messaging/RabbitMqConnection.cs` (`Topology`): declare the `ai.jobs` queue, bound to `crawl` and to the `crawl.requeue`
  headers exchange (`site=ai`), so AI retries reuse the delay tiers and the DLQ.
- `src/Scraper.Worker/Program.cs`, `Services.cs`: add `AiConsumerService` (own prefetch, e.g. 4).
- `src/Scraper.Migrator`: nothing new (it applies migrations).

**New**
- `Domain/Entities/Chunk.cs` (`PageChunk`), `Domain/Entities/AiUsage.cs`, `Domain/Enums` (`AiOperation`, `AiJobType`).
- `Application/Abstractions/Ai.cs`:
  - `ILlmClient.CompleteAsync(LlmRequest) -> LlmResponse(Text, InputTokens, OutputTokens, Model)`, supports JSON-schema/JSON mode.
  - `IEmbeddingClient.EmbedAsync(IReadOnlyList<string>) -> EmbeddingResult(Vectors, Tokens, Model, Dimensions)`.
  - `IAiCache`, `IAiUsageRecorder`, `IAiJobQueue`, `AiJob` record (`Type`, `PageVersionId`/`ChunkIds`, `ContentHash`, `Attempt`).
- `Application/Common/ContentHashing`: `AiCacheKey(model, promptVersion, input)` (reuses `ContentHasher`'s SHA-256).
- `Infrastructure/Ai/OpenAiLlmClient.cs`, `OpenAiEmbeddingClient.cs` (typed `HttpClient`, key from environment only, retry on 429/5xx honouring
  `Retry-After`, throttled through Redis), `AiCache.cs`, `AiUsageRecorder.cs`, `RabbitMqAiJobQueue.cs`, `RabbitMqAiJobConsumer.cs` (reuse
  `JobFailurePolicy`/`BackoffPolicy`: transient -> delay tier, permanent/exhausted -> DLQ with error).
- `Application/Features/Ai/ProcessAiJob.cs`: `ProcessAiJobCommand` dispatching by job type (`ChunkPage`, `EmbedChunks`, later `ExtractGraph`, `ResolveEntities`).
- `prompts/` directory and a `PromptTemplate` loader with a version string.

**Tables (migration `AddVectorAndAiUsage`)**
| Table | Columns |
|---|---|
| (extension) | `CREATE EXTENSION IF NOT EXISTS vector` |
| `ai_cache` | `key` (PK, sha256 of model + prompt version + input), `kind` (`embedding`/`completion`), `model`, `payload` (jsonb or `vector`), `input_tokens`, `output_tokens`, `created_at` |
| `ai_usage` | `id`, `at`, `operation` (`embed`/`chat`), `purpose` (`index`/`extract`/`ask`/`eval`/`judge`), `model`, `input_tokens`, `output_tokens`, `cost_usd` (computed from config prices), `cache_hit`, `content_hash`, `job_id`, `latency_ms`, `error` |
| `ai_dead_letter` | `id`, `job_type`, `payload` (jsonb), `attempts`, `error`, `status`, `created_at` (or reuse `dead_letter` with a nullable `crawl_id`: decided in review) |

**Tests** (`tests/Scraper.UnitTests`, each with `/// <summary>`): cache-key stability, cost computation from configured prices, job serialization,
failure policy for AI errors (429 -> retry with `Retry-After`, invalid key -> permanent), fakes `FakeLlmClient` / `FakeEmbeddingClient` in a test helper.

**Commit:** `feat(ai): pgvector image, AI abstractions, usage and cache tables, AI job queue`.

## 2. Stage 2: chunking and embedding ingest  [A][ENG]

**Changed**
- `Application/Features/Processing/ProcessCrawlJob.cs`: after a page gets a **New** or **Changed** version, publish `ChunkPage(pageVersionId)`
  (after the version is saved, so a terminal row still implies the follow-up exists; idempotent by `(page_version_id)`).
- `Application/Features/Crawls/MaintainCrawls.cs`: re-publish lost AI jobs for current versions that have no chunks (same self-healing idea as crawl jobs).
- `Infrastructure/Persistence/Repositories.cs`: `IChunkRepository`.

**New**
- `Domain/Documents/Chunker.cs` (pure, unit-tested): structure-aware. Walks `ContentBlock`s, starts a new chunk at each heading, keeps the **heading path**
  (`H1 > H2 > ...`), never splits a table mid-row (an oversized table splits between rows and repeats the header row), splits long paragraphs on sentence
  boundaries with overlap, merges tiny blocks. Two settings behind `ChunkingOptions` (A: structure-aware, ~350 tokens, no overlap; B: sentence windows,
  ~200 tokens, 40 overlap) so Part B can compare them (`ChunkSetting` stored on the chunk).
- `Application/Features/Ai/ChunkPageHandler.cs`: loads the version, chunks, stores `page_chunk` rows keyed by `(page_version_id, chunk_index)`, enqueues `EmbedChunks`.
- `Application/Features/Ai/EmbedChunksHandler.cs`: per chunk, `ai_cache` lookup by content hash; only misses go to `IEmbeddingClient` (batched); writes
  `chunk_embedding`; records `ai_usage` (cache hits with cost 0).
- **Re-indexing:** a new page version creates new chunks and sets the previous version's chunks `is_current = false` (retrieval filters `is_current`). Old chunks are
  kept for provenance but never retrieved. Identical chunk text across versions reuses the cached embedding (no second embedding call).

**Tables (migration `AddChunks`)**
| Table | Columns |
|---|---|
| `page_chunk` | `id` (bigserial), `page_id`, `page_version_id`, `version_no`, `chunk_index`, `site_key`, `source_url`, `heading_path` (text), `text`, `token_count`, `content_hash`, `chunk_setting`, `is_current`, `search_vector` (generated tsvector, GIN), `created_at`; unique `(page_version_id, chunk_index, chunk_setting)`; index `(site_key, is_current)` |
| `chunk_embedding` | `chunk_id` (PK, FK, cascade), `model`, `dimensions`, `embedding vector(N)`; HNSW index (`vector_cosine_ops`) |

Vector store choice: pgvector, justified against Qdrant in the report (one database, transactional with chunk provenance and re-indexing, SQL joins with the
`tsvector` index and the graph tables; Qdrant would add a service and a second consistency boundary). The dimension `N` is fixed in the migration, so a model
change with another dimension is a new column/migration: recorded as a limitation.

**Tests:** chunker (heading path, table kept whole and split between rows, sentence overlap, determinism, empty page, listing exclusion), embed handler with fakes
(cache hit makes zero client calls, usage recorded), re-index (v2 marks v1 chunks not current, unchanged chunk text reuses the embedding).

**Commit:** `feat(ai): structure-aware chunking and embedding ingest jobs with re-indexing`.

## 3. Stage 3: hybrid search, /ask (rag), eval draft and runner  [A][B][API/UI]

**New**
- `Application/Abstractions/SearchReadModels.cs` + `Infrastructure/Persistence/ChunkSearchRepository.cs`: keyword search over `page_chunk.search_vector`
  (`websearch_to_tsquery`), vector search (`<=>` cosine, top-k), **reciprocal rank fusion** (`score = sum 1/(60 + rank)`), `site` filter, `is_current = true`.
- `Application/Features/Search/HybridSearch.cs`: `HybridSearchQuery(q, site, k)` embeds the query through `IEmbeddingClient` (cached; the one embedding that may happen
  on the request path is the query itself, the documented exception: see risks), returns chunks with keyword rank, vector rank, fused score.
- `Application/Features/Ask/AskHandler.cs`: `AskCommand(question, mode, site?)` -> retrieve top-k, build the prompt from `prompts/ask.v1.md` (answer **only** from the
  numbered chunks, one citation per claim as `[n]`, say "not found in the sources" otherwise), parse, **drop citations to chunk ids that were not retrieved**, attach
  `{url, snippet}` from the stored chunk text, refuse when retrieval is below a threshold or the model says the sources do not contain the answer. Multi-source:
  retrieval takes top-k per site (round-robin / per-site quota) before fusion so answers can cite two sites.
- `Api/Controllers/AskController.cs` (`POST /api/v1/ask`), `SearchController` addition `GET /api/v1/search/hybrid?q=&site=` (viewer + admin, same auth).
- `Application/Features/Ask/CostReport`: `GET /api/v1/ai/usage` (totals by purpose/model/day) used by the cost report in stage 5.
- `eval/questions.json`: **draft of 30 questions** over the real job data (counts: 10 single fact, 6 multi-source, 8 multi-hop, 2 listing, 4 unanswerable), each
  `{id, category, question, expected_answer, source_urls[]}`. Drafted from stored documents (optionally LLM-assisted via a one-off script), marked `"verified": false`
  until **you check every question against the pages**; I do not mark any as verified.
- `scripts/eval.mjs`: runs all questions against `POST /api/v1/ask` (modes `rag`, later `graph`), computes per category **Recall@5** (an expected URL in the top 5
  retrieved sources), **answer correctness** (LLM judge through the same `ILlmClient`, prompt `prompts/judge.v1.md`; plus a `--sample 10` export for the required
  hand-check of agreement), **refusal rate** on unanswerable questions; writes `eval/results.<mode>.json` and a markdown table.
- Chunking comparison: `scripts/eval.mjs --chunk-setting A|B`, results in `eval/results.chunking.md`.
- **[BONUS]** `Infrastructure/Ai/LlmReranker.cs` behind `IReranker` (re-ranks the fused top 20 to 5), `--rerank` flag, before/after table.

**Tests:** RRF fusion maths, citation filtering (cites to non-retrieved chunks removed), refusal path, prompt builder, recall@k computation, eval metrics.

**Commit:** `feat(search): hybrid retrieval, cited /ask (rag), eval question draft and runner`.

## 4. Stage 4: graph  [C1]

- **Ontology first (`graph/ontology.md`), reviewed by you before any extraction code.** Proposal for job data (the PDF's course catalog does not exist in our sites):
  - Node types (6, approved): `Job` (same entity when same source URL), `Company` (same normalized name), `Skill` (same normalized name, with a small alias list: "JS" = "JavaScript"),
    `Location` (same normalized place; country/region), `Category` (same normalized name), `Seniority` (same level after aliases).
  - Edge types (6) with allowed source -> target and properties: `POSTED_BY` Job -> Company; `REQUIRES_SKILL` Job -> Skill (`kind`: required | nice_to_have);
    `LOCATED_IN` Job -> Location (`remote`: true/false); `IN_CATEGORY` Job -> Category; `HAS_SENIORITY` Job -> Seniority; `PART_OF` Skill -> Skill (only when the page states it, e.g. "React/Next.js").
  - Identity rules per type, the looser resolution rules (company legal suffixes, skill aliases) listed separately because their merges go into the hand check.
- **Extraction** (`Application/Features/Graph/ExtractGraphHandler.cs`, job `ExtractGraph(chunkId)`): Phase 1 `Fields` are mapped directly to nodes/edges (company, category,
  region, jobType) **without the LLM**; the LLM only extracts skill requirements and relations from the text, with JSON-schema output validated by `OntologyValidator`
  (unknown types, wrong source/target types, missing span, span not a substring of the chunk -> rejected and logged in `kg_extraction_log`). Cache by chunk content hash + prompt version.
- **Entity resolution** (`Domain/Graph/EntityResolver.cs`, pure): normalization (case, accents, punctuation, suffixes Inc/GmbH/Ltd), per-type identity key, rule 2 for near matches
  (same normalized core + same location), originals kept in `kg_alias`; every merge is logged with the rule name; `scripts/export-merges.mjs` samples 20 merges for the hand check.
- **Storage** per the PDF, plus bookkeeping: `kg_node`, `kg_alias`, `kg_edge`, `kg_evidence` (exact layout of the PDF, `vector(N)` embedding on `kg_node` so questions can be matched to nodes),
  `kg_merge_log` (`node_id`, `merged_name`, `rule`, `created_at`), `kg_extraction_log` (`chunk_id`, `status`, `error`, `raw_output_hash`).
- **Updates** (`ReconcileGraphHandler`): on a new page version, delete that page's `kg_evidence` for older versions, re-extract the new version, then delete edges and nodes left with no evidence
  (the PDF's two statements). Idempotent; triggered from the same hook as re-embedding.
- **Graph retrieval** (`Infrastructure/Persistence/GraphReadRepository.cs`): entity linking (aliases by `pg_trgm`/exact + node-embedding similarity), **`WITH RECURSIVE`** traversal
  with depth limit (default 2, configurable up to 6), cycle guard, evidence join; `AskCommand` with `mode: "graph"` gives the LLM the facts (one line per edge with its evidence chunk) plus the
  chunks behind them, cites source URLs, and returns the **subgraph** (nodes, edges, evidence URLs) in the response. `GET /api/v1/graph/nodes/{id}/neighbors?depth=`, `GET /api/v1/graph/search?q=`.
- **Comparison:** `scripts/eval.mjs --mode graph` vs `--mode rag`, per category, with an analysis of why graph does or does not win on multi-hop (job data has shallow chains: see risks).
  Three failures examined for the report. **[BONUS]** `LINKS_TO` edges from `PageLink` (Job/Company/Category pages), with a with/without comparison.
- Tests: ontology validator (rejects free-form edge types, wrong endpoint types, span not in chunk), resolver (alias merge, suffix, initial rule, no false merge), recursive query on an
  in-memory fixture graph (SQL shape tested against Postgres only in the e2e CI job), update flow (edge loses its only evidence -> deleted).

Migrations: `AddKnowledgeGraph`. **Commit** per sub-step is fine, but the stage ends with `feat(graph): ontology, extraction, entity resolution, recursive traversal and graph /ask`.

## 5. Stage 5: UI, cost report, report skeleton  [API/UI][REP][C1]

- Client (`src/Scraper.Client/src`, existing domain / application / infrastructure / presentation layout):
  - `pages/AskPage.tsx` (question box, answer with numbered citations opening the source page/document, **RAG / GraphRAG toggle** [C1], refusal state, snippet popovers).
  - `pages/GraphPage.tsx` + `components/GraphView.tsx` (Cytoscape.js: node search, neighborhood at depth 1..3, **click an edge to list its source URLs and spans**) [C1].
  - `pages/AiCostPage.tsx` (totals and per-day by purpose/model, cache hit ratio, cost per 1000 chunks) [ENG].
  - `Layout.tsx`/`App.tsx` routes and nav; new ports/hooks/repositories/models.
  - DTOs and hooks mirror the new endpoints; Vitest tests for the citation renderer and graph data mapper.
- Admin action to (re)index: `POST /api/v1/ai/reindex` (enqueue only).
- `docs/report/report.html` + `build-report.mjs`: add the Phase 2 skeleton: updated architecture diagram, sequence diagram URL -> cited answer, chunking choice and two-setting comparison, models +
  one alternative each + total cost, ontology and merge-check results, eval per category (RAG vs GraphRAG) and three failure analyses. Numbers stay empty placeholders until measured.
- README: declare **Track 1** (due end of week 1), document new env/config, `OPENAI_API_KEY` usage, new endpoints.
- Deliverables checklist: `eval/questions.json` + results, `graph/ontology.md`, `prompts/`, database dump script (`scripts/dump-db.sh`, no secrets), report, video script outline (single fact, multi-source, multi-hop, refusal, changed page updating the answer, graph view, eval results; max 10 min).

**Commit:** `feat(client): Ask page, graph view, AI cost report; docs: Phase 2 report skeleton`.

## Required vs Track 1 only

| Item | Part A | Part B | Track 1 only | Notes |
|---|:-:|:-:|:-:|---|
| pgvector, abstractions, queue, cache, cost (stage 1) | x | | | also the 5 engineering points |
| chunking + comparison, embeddings, re-indexing (stage 2) | x | | | |
| hybrid retrieval, cited /ask rag, refusals, multi-source (stage 3) | x | | | |
| 30 questions + eval runner + metrics (stage 3) | | x | | judge hand-check of 10 answers |
| ontology, extraction, resolution, kg tables, traversal, updates, /ask graph, comparison (stage 4) | | | x | worth 30 |
| `GET /graph/...`, `mode` toggle, graph view (stages 4-5) | | | x | |
| Ask page (stage 5) | x | | | |
| cost report, report skeleton (stage 5) | x | x | | |
| re-ranking | | | | bonus 4, any track |
| link-table edges | | | x | bonus 4 |

## Ambiguities and risks in the PDF

See the list reported in chat; the same list is kept here so the decisions are traceable.

1. **The worked example does not fit our data.** The PDF is a course catalog (Course -> Course prerequisites, depth 3+). Our sites are job boards; relations are shallow
   (Job -> Skill <- Job). "Multi-hop" questions and the expected GraphRAG win on them must be designed around Job/Company/Skill/Location (for example "companies hiring for X that also hire in Y").
   The PDF allows "other themes" but says nothing about re-using the Phase 1 sites; I read it as allowed. **Decision needed.**
2. **File name:** you wrote `docs/phase2.pdf`; the file is `docs/Distributed Web Scraper — Phase 2 RAG and GraphRAG.pdf`. Read in full (11 pages).
3. **"Never inside an API request" vs `/ask` and query embedding.** `/ask` must call the LLM and embed the question at request time. Read as: ingest/extraction/embedding of content is queued; the single
   interactive answer and the query embedding are the unavoidable exceptions, still through the same interfaces, cost-recorded and cached. **Please confirm** (the alternative, an asynchronous ask with polling, is possible but worse for the UI and the video).
4. **Retrieval hit on a large changing corpus:** listing pages change every crawl and would flood chunks/embeddings (cost, noise). I plan to embed only job-detail, company and category pages (a `chunk` flag per site config).
   Also Arbeitnow is capped at 700 pages and the Remote OK content is `robots`-restricted for AI training ("content signals reserve AI training", README compliance table): sending that text to an external embedding/LLM service needs a decision.
   **Compliance risk:** Phase 1 README states "no page content is sent to any AI service"; this is now false and must be rewritten, and Remote OK's reserved AI-training signal should be checked (inference/RAG is not training,
   but it is a judgment call for the report). Option: exclude `remoteok` from the embedding/extraction or use a local model (Ollama) for it.
5. **Model/cost:** the PDF allows any model "hosted or local" and demands justification, alternative and total cost. OpenAI is fixed by your rules; I need the exact model names and prices to put in configuration
   (not in code). Embedding dimension is fixed per migration (the PDF example uses `vector(1024)`; `text-embedding-3-small` is 1536, `-large` 3072, or OpenAI `dimensions` can reduce it). **Decision needed: which models and dimension.**
6. **Cost of indexing is unknowable before the crawl:** budget guard needed (a monthly cap in configuration that makes AI jobs park instead of spend). I plan one.
7. **"Cache by content hash" and "cost recorded per call"** interact: a cache hit is a "call" with zero cost; the report must separate real spend from avoided spend. Assumed.
8. **Ground truth for the 30 questions** depends on what the crawl contains the day you check them (pages change, listings churn). Freeze a snapshot (export of `page_version` ids) and write the expected URLs against versions, otherwise Part B is not reproducible.
9. **Judge agreement:** if an LLM judges, the PDF wants a hand-check of 10 answers and the agreement rate; that needs your time. The eval script will export the sample.
10. **"Hand-check 20 merges"** is manual work (you); I generate the sample, you verify, I report the count. Merge precision depends on having enough real duplicates (company name variants across the three sites); if there are too few, the sample may be smaller than 20.
11. **Graph retrieval "relevant edges"** and entity linking are under-specified (LLM entity mention extraction vs string/alias match vs node embeddings). I plan alias/trigram match plus node-embedding similarity, no extra LLM call on the query path beyond the answer.
12. **Track switch:** you may drop to Track 2 later; the stage 4 tables are independent of stages 1-3 so that switch costs only stages 4-5 UI.
13. **Declare the track in the README by the end of week 1** (the PDF's date is Nov 22, 2026; today is Dec 15, 2026, so the deadline may already have passed; I treat it as a README line to add now).
14. **Database dump** deliverable: with pgvector it needs the extension on restore; the dump script will use `pg_dump` custom format and I will document `CREATE EXTENSION`.
15. **Docker data volume:** switching the Postgres image from `postgres:17-alpine` to the pgvector image keeps the data directory, but musl (alpine) vs Debian collation differences can corrupt text indexes on an existing volume. For a dev volume, re-create it (`docker compose down -v`) or reindex; I will note it.
16. **.NET 11 and the `Pgvector.EntityFrameworkCore` package version** compatibility with the repo's EF Core version is not verified; checked at the start of stage 1.
