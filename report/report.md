# Phase 2 report: RAG and GraphRAG (Track 1)

Track declared: **Track 1, GraphRAG**. Bonus attempted: re-ranking and link-table edges (both implemented, **not yet measured**).

> How to read this file: every statement below is something the code or a command output shows. Where a number or an analysis
> has to come from a real run or from you, it says `TODO` and nothing is filled in. Sections follow the five items the PDF asks for.

## 0. State of the evidence

| Item | Status |
|---|---|
| Build, unit tests (217), JS tests (17), client lint / tests (15) / build | pass at the last commit |
| New SQL (hybrid search, graph tables, traversal, node embeddings, merge candidates) | executed against a throwaway pgvector container during development |
| A real model call (embedding, extraction, answer, judge) | **not run yet**: TODO(measure) |
| Indexing of the crawled pages (chunks, embeddings, graph) | **not run yet**: the dump in `db/dump.sql` has crawl data and empty `ai_*`, `page_chunks`, `chunk_embeddings`, `kg_*` tables |
| `eval/results.json` | **not produced yet**: needs a run of `scripts/eval.mjs` for both modes |
| `report/cost.md` | **not produced yet**: needs `scripts/cost-report.mjs` after indexing |
| Gold answers | all 30 are `"gold_status": "needs human check"`; gold evidence is by page URL, chunk ids are added by `scripts/eval-resolve-chunks.mjs` after indexing |
| Graph view (Cytoscape.js) | built and type-checked; not looked at in a browser with real data |

## 1. Architecture and sequence (URL to cited answer)

Phase 1 diagram plus the AI path. Names are the real queue, job and table names.

```mermaid
flowchart LR
  subgraph Phase1[Phase 1]
    C[Crawl jobs] --> W[Workers] --> PV[(pages, page_versions, page_links)]
  end
  PV -->|new current version| R[AI reconciler]
  R -->|ChunkPage| Q[(RabbitMQ ai.jobs\nretry, backoff, dead letter)]
  Q --> AW[AI workers]
  AW -->|chunk| PC[(page_chunks)]
  AW -->|EmbedChunks| GW
  AW -->|ExtractGraph| GW
  GW[AiGateway\ncache by sha256, rate limit, budget, cost] --> LLM[ILlmClient / IEmbeddingClient\nOpenAI implementation]
  GW --> U[(ai_cache, ai_usage)]
  AW --> CE[(chunk_embeddings, pgvector)]
  AW --> KG[(kg_node, kg_alias, kg_edge,\nkg_evidence, kg_merge_log, kg_extraction_log)]
  API[API /ask] --> CE
  API --> KG
  API --> GW
```

```mermaid
sequenceDiagram
  participant Crawl as Crawl worker
  participant Rec as AI reconciler
  participant Q as ai.jobs
  participant AW as AI worker
  participant DB as PostgreSQL
  participant U as User / UI
  participant API as API /ask
  Crawl->>DB: new page version (current)
  Rec->>Q: ChunkPage(version)
  Q->>AW: ChunkPage
  AW->>DB: page_chunks (old version's chunks is_current=false)
  AW->>Q: EmbedChunks, ExtractGraph
  AW->>DB: chunk_embeddings (cached by content hash), kg_* with evidence
  U->>API: POST /ask {question, mode}
  API->>DB: rag: tsvector + vector, fused by RRF / graph: link entities, WITH RECURSIVE traversal
  API->>API: refuse if closest chunk is farther than Ai:AskMaxDistance
  API->>API: answer model, then citation check (drop uncited or non-retrieved claims)
  API-->>U: answer, numbered citations (URL + snippet), subgraph + evidence for graph mode
```

Rules that hold in code: model work is a queued job (the API only enqueues, except the one interactive answer, the question
embedding and judge calls); jobs are idempotent; the cache key is `sha256(model | prompt version | input)`; every call is a row in
`ai_usage` (a cache hit has cost 0); prompts are versioned files in `prompts/`; model output is validated before storage.

## 2. Chunking: choice and comparison

Two settings are configured in `Ai:ChunkingSettings` (tokens are estimated as characters / 4):

| Setting | Mode | Max tokens | Overlap |
|---|---|---|---|
| `structure` (default, `Ai:ChunkSetting`) | headings kept, one section per chunk where it fits | 350 | 0 |
| `sentence-window` | sentence windows | 200 | 40 |

Vector store: pgvector (HNSW, cosine) in the existing PostgreSQL, so re-indexing is transactional and filters are SQL.
Alternative not used: a separate vector database (the repo's compose does not use the Qdrant container that is on this machine).

Comparison (run `scripts/eval.mjs --mode rag` once per `Ai:ChunkSetting`, then re-index):

| Setting | Chunks | Recall@5 | Correctness | Answer latency |
|---|---|---|---|---|
| structure | TODO(measure) | TODO(measure) | TODO(measure) | TODO(measure) |
| sentence-window | TODO(measure) | TODO(measure) | TODO(measure) | TODO(measure) |

Choice and why: TODO(write after the comparison).

## 3. Models, alternatives and cost

Configured (`appsettings.json`, section `Ai`; **placeholders until you confirm them against your OpenAI account**):

| Role | Model | Price per 1M tokens (in / out) |
|---|---|---|
| Embedding | `text-embedding-3-small`, 1536 dimensions | $0.02 / $0 |
| Answer, extraction, judge | `gpt-4o-mini` | $0.15 / $0.60 |

Monthly budget guard `Ai:MonthlyBudgetUsd` = 10; 300 requests per minute shared by all workers; `Ai:ExcludedSites` = `remoteok`.
One alternative per role and why it was not chosen: TODO(write).

Total cost of indexing, cost per job type, cache hits: **`report/cost.md`** (generate with `node scripts/cost-report.mjs` after
indexing; it reads the `ai_usage` ledger through `GET /api/v1/ai/usage`). The ledger groups by purpose, which maps to job types as
follows: `Index` = EmbedChunks (and graph node embeddings), `Extract` = ExtractGraph, `Ask` = answers and re-ranking, `Judge` =
judge, groundedness and the entity-merge check. Numbers: TODO(measure). Cache hit ratio on a second index run: TODO(measure).

## 4. Ontology, extraction and the merge check

Ontology document: [graph/ontology.md](../graph/ontology.md) (definition and example per type). Summary:

- Node types (6): Job, Company, Skill, Location, Category, Seniority.
- Edge types (6, plus one built from links): `POSTED_BY`, `REQUIRES_SKILL` (`kind`: required | nice_to_have), `LOCATED_IN`, `IN_CATEGORY`,
  `HAS_SENIORITY`, `PART_OF`; bonus `LINKS_TO` comes from the crawler's link table and is never model output.
- Extraction uses a strict JSON schema generated from the ontology (prompt `prompts/extract.v5.md`) and the output is validated again
  before storage (endpoint types, verbatim span). Every edge has at least one `kg_evidence` row (chunk, page version, URL, span).
- Entity resolution: rules `exact`, `suffix`, `alias`, `accent`; last resort `llm` (`prompts/merge.v1.md`), conservative, only for strict
  word-subset candidates. Every merge is a `kg_merge_log` row.
- Company profile pages (`/company/...`) are not sent to the model: the ontology has no edge that starts at a Company, so they are logged as `skipped` in
  `kg_extraction_log` (reason and URL). They stay searchable by RAG; graph mode cannot use their text.
- Update flow: delete the evidence of the old version's chunks, re-extract, delete edges without evidence, then nodes without edges.

Measured on the indexed data (all TODO until indexing has run):

| Quantity | Value |
|---|---|
| Nodes / edges (`GET /graph/stats`) | TODO(measure) |
| Model outputs rejected by the validator (`kg_extraction_log`) | TODO(measure) |
| Merges logged / of which `llm` | TODO(measure) |
| Hand check of 20 merges (`node scripts/export-merges.mjs`) | TODO: correct / 20 |
| Update-flow demonstration (change a page, re-crawl, answer and graph change) | TODO(demo) |

## 5. Evaluation (30 questions)

`eval/questions.json`: 10 single-fact, 6 multi-source, 8 multi-hop, 2 listing, 4 unanswerable. Gold answers are drafts marked
`needs human check`; results are not final until you have checked them.

Metrics (`scripts/eval.mjs`, definitions in `eval/README.md`): Recall@5 of the expected pages, correctness by an LLM judge,
groundedness (all claims supported by the cited snippets), refusal rate on unanswerable questions. Output: `eval/results.json`
(both modes per category and per question).

| Category | n | RAG Recall@5 | RAG correct | Graph Recall@5 | Graph correct |
|---|---|---|---|---|---|
| single-fact | 10 | TODO | TODO | TODO | TODO |
| multi-source | 6 | TODO | TODO | TODO | TODO |
| multi-hop | 8 | TODO | TODO | TODO | TODO |
| listing | 2 | TODO | TODO | TODO | TODO |
| unanswerable (refusal rate) | 4 | TODO | | TODO | |

Groundedness RAG / Graph: TODO / TODO. Judge against your hand check of 10 answers (`--sample 10`): TODO agreement.

Bonus comparisons (each needs two runs): re-ranking (`Ai:RerankTop` 0 against a positive value) TODO(measure); link edges
(`Ai:GraphLinkEdges` false against true) on multi-hop questions TODO(measure).

### Three failures (the PDF asks for three)

For each: the question, what RAG returned, what GraphRAG returned, the root cause, the fix or the limit.

1. TODO
2. TODO
3. TODO

## 6. API and UI delivered

| Endpoint | Purpose |
|---|---|
| `GET /api/v1/search/hybrid` | keyword + vector search over chunks, with scores |
| `POST /api/v1/ask` | `mode` = `rag` or `graph`; cited answer, retrieved sources, subgraph for graph mode |
| `GET /api/v1/graph/nodes/{id}/neighbors?depth=` | the subgraph around a node, evidence on every edge |
| `GET /api/v1/graph/search`, `/graph/stats`, `/graph/merges` | node search, counts, merge sample |
| `GET /api/v1/ai/usage` | cost ledger totals by purpose, model, day |
| `POST /api/v1/ai/reindex` (admin), `GET /api/v1/chunks?url=` | queue re-indexing; chunk ids of a page |
| `POST /api/v1/eval/judge`, `/eval/grounded` (admin) | judges used by the evaluation script |

UI: **Ask** page (RAG / GraphRAG toggle, numbered citations that open the source, subgraph and the evidence path for graph mode),
**Graph** page (node search and neighbourhood drawn with Cytoscape.js, click an edge for its source URLs and exact text), **AI cost** page.

## 7. Compliance and limits

Remote OK is excluded from AI processing (`Ai:ExcludedSites`); We Work Remotely and Arbeitnow page text is sent to the model provider
for inference. `OPENAI_API_KEY` is read only from the process environment. Known limits: model names and prices are placeholders to
confirm; job pages are shallow, so graph chains are short (TODO(analysis): what this did to the multi-hop results); tokens for chunk
sizing are estimated; the thresholds `Ai:AskMaxDistance` = 0.7 and `Ai:GraphLinkMaxDistance` = 0.4 are starting guesses, not tuned.

## 8. Video

At most 10 minutes: a single-fact, a multi-source and a multi-hop question with working citations, an unanswerable question refused,
a changed page updating the answer, the graph view, and the evaluation results. Outline: [docs/report/video-outline.md](../docs/report/video-outline.md). Link: TODO.
