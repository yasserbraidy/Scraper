# Phase 2 report: RAG and GraphRAG (Track 1)

Track declared: **Track 1, GraphRAG**. Bonus: re-ranking and link-table edges are implemented but **not measured** (section 5).

**Data: a fresh crawl of We Work Remotely and Arbeitnow made on 2026-12-16 (12:03 to 12:10 UTC), re-indexed and re-evaluated the same day.** The earlier Phase 1 snapshot submission is kept as the git tag `snapshot-final` and the branch `snapshot-submit`; its numbers are quoted below only where marked "snapshot".

> How to read this file: every number comes from `eval/results.rag.json`, `eval/results.graph.json`, `report/cost.md`, the database
> (queries listed in `docs/run-log.md`, Run 7), `docs/graph-diagnosis.md` or `docs/run-log.md`; each analysis names its source file. Where nothing was measured, the text says
> "not measured" instead of a number. Sections follow the five items the PDF asks for.

## 0. State of the evidence

| Item | Status |
|---|---|
| Unit tests | `node --test scripts/*.test.mjs`: **25 of 25 passed**, rerun on 2026-12-16 after the fresh-crawl changes. **268 .NET unit tests passed** on 2026-12-16 after the last code change (a fix so that an answer cut off at the output limit is reported and not cached; before it, 263 at the last ontology change, `docs/graph-diagnosis.md`). Client checks: not rerun for this report |
| Data | fresh crawl on 2026-12-16 with the compliant crawler: arbeitnow (max 160 pages) and weworkremotely (max 140 pages), Full mode, about 7 minutes (`docs/run-log.md`, Run 7). Remote OK was not crawled and stays excluded from AI |
| Indexing | done: **3,668 current chunks** (arbeitnow 1,892, weworkremotely 1,776), 2,109 graph nodes, 4,161 edges (808 of them `LINKS_TO` from the link table), 5,497 evidence rows. 0 dead letters, 0 chunks without an embedding at the end |
| Real model calls (embedding, extraction, answer, judge) | done: 8,332 paid calls, **$1.92** in total (`report/cost.md`) |
| Final eval | both modes run on the fresh database and **rerun at 13:28 UTC on the final `eval/questions.json`** (after q12 and q13 were replaced by cross-site questions): `eval/results.rag.json`, `eval/results.graph.json`, `eval/results.json`. Most model answers and judge verdicts of a rerun come from the cache (83 of the 89 new ask calls of this rerun were cache hits), so a rerun is **not an independent sample**; the previous runs are in `eval/prev/` (`results.*.json` before the q02/q07/q08 corrections, `results.*.v2.json` before the cross-site replacement) |
| Gold answers | **0 of 30 are human checked.** All 30 are `verified against stored chunks (auto)`: 26 answerable questions rebuilt or re-verified by `scripts/eval-regenerate.mjs` against pages re-fetched on 2026-12-16, 4 unanswerable kept. The list to hand-check is `eval/changed-questions.md`. **After the eval run I corrected three gold entries** (q02 replaced because "50 - 150 $" was an hourly rate for a contractor role, not a salary; q07 reworded to "location" because the answer is a country; q08 gold text fixed to the stored "Populierestraat 18/A,9550Herzele" instead of "A,9550Herzele"). **The result files and every number in section 5 come from the run before these three edits**: q02's row is the old Cinder question, q07 and q08 were scored against the old wording or gold. The eval was not rerun, so the numbers need a rerun to match the final question file |
| Judge against a human | **9 of 10 agree (90 %)** on 10 RAG answers hand-graded in `eval/handcheck.rag.md`. Those 10 answers are from the earlier snapshot run and its old questions, **not from this run**; the judge was not re-checked against a human on the fresh run |
| Graph view (Cytoscape.js) | built and type-checked; opened with the real graph data in the recorded demo, where the view looked cluttered at two hops (best used at one hop) |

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
Alternative not used: a separate vector database (`docker-compose.yml` has none).

**Choice: `structure`. The comparison with `sentence-window` was not run**, so there is no measured Recall@5, correctness or
latency for `sentence-window`, and no claim that `structure` is better. All results in this report use `structure`
(3,668 current chunks on the fresh database, `docs/run-log.md` Run 7). What the results show for it: RAG Recall@5 is 100.0 % on the 10 single-fact questions and
76.3 % overall (`eval/results.rag.json`). The reason for the choice is a design reason, not a measured one: a chunk keeps its heading
path, and `kg_evidence` and the citations point at chunks.

Known defect of this setting: `weworkremotely.com/company/...` pages store their header block twice. For
Anthropic, chunks 1 and 2 reappear as chunks 3 and 4 (the same for Coinbase and Databricks), observed in `page_chunks` of the
snapshot database and again on the pages of the fresh crawl (for example `weworkremotely.com/company/acera`). It adds duplicate hits to retrieval; it does not change the facts on the page.

## 3. Models, alternatives and cost

Configured (`appsettings.json`, section `Ai`; **placeholder prices until confirmed against an OpenAI account**; the cost in
`report/cost.md` is computed by the app at these prices, it is not read from an invoice):

| Role | Model | Price per 1M tokens (in / out) |
|---|---|---|
| Embedding | `text-embedding-3-small`, 1536 dimensions | $0.02 / $0 |
| Answer, extraction, judge | `gpt-4o-mini` | $0.15 / $0.60 |

The ledger records the model name the API returns (`report/cost.md`, "By model"): chat calls appear as `gpt-4o-mini-2024-07-18`
(7,155 calls, none from cache, $1.91); 7,499 further rows appear under `gpt-4o-mini` (7,487 cache hits; the other 12 are not cache hits and cost
$0.0000, not investigated); embeddings as `text-embedding-3-small` (6,742 calls, 5,577 cache hits, so 1,165 paid, $0.0111). Paid calls:
7,155 + 12 + 1,165 = 8,332, the same total as the purpose table below. Monthly budget guard `Ai:MonthlyBudgetUsd` = 10;
300 requests per minute shared by all workers; `Ai:ExcludedSites` = `remoteok`.

**Alternatives: none was run.** One named alternative per role, each only considered, never tried, so none of these is a measured result:

| Role | Used | Alternative named | Why it was not used (not run) |
|---|---|---|---|
| Embedding | `text-embedding-3-small` | `text-embedding-3-large` | about 6.5 times the price per token ($0.13 against $0.02 per 1M, list price) for an index that is already small; whether it would raise Recall@5 was not tested |
| Answer, extraction, judge | `gpt-4o-mini` | `gpt-4o` | much higher price per token, and the 1 USD budget cap was already crossed with the small model; whether it extracts or judges better was not tested |
| Vector store | pgvector (HNSW, cosine) in the existing PostgreSQL | a dedicated vector database such as Qdrant | one more service to run (`docker-compose.yml` has none) and re-indexing would no longer be transactional with the chunk rows; it was not tried |

**Phase 1 data:** no change to the Phase 1 data was needed. Phase 1 already stores each page version as typed blocks (heading, paragraph, list, table), not as flat text, so the chunker reads them directly; Phase 2 only added tables (chunks, embeddings, graph) and the AI queue (`docs/phase2-plan.md`, section 0).

### Cost (`report/cost.md`)

| Purpose | Calls | Cache hits | Cost (USD) |
|---|---:|---:|---:|
| Extract (ExtractGraph) | 13,257 | 6,991 | $1.74 |
| Ask (answers and re-ranking) | 727 | 398 | $0.1292 |
| Judge (judge, groundedness, merge check) | 884 | 247 | $0.0326 |
| Index (EmbedChunks, node embeddings) | 6,528 | 5,428 | $0.0110 |
| **Total** | 21,396 (8,332 paid) | 13,064 (61.1 %) | **$1.92** |

- **Total project spend including indexing is $1.92, above the 1 USD cap** (and well below the $10 monthly budget guard). The cap was already crossed in the snapshot
  work ($1.20, ontology re-extraction in Round 2, `docs/graph-diagnosis.md`); the fresh crawl and its evals added about $0.72 (rounded).
- Where the $1.92 went: the snapshot work $1.20 (ledger $1.2035 before this run); the fresh run from $1.2035 to $1.92 (about $0.72): indexing the fresh pages took the ledger from $1.2035 to $1.8757 (about $0.67, which includes about $0.03 of demo rehearsal questions asked in the app and the retries described below), and both evals added about $0.03 ($1.8757 to $1.91).
  The 2026-12-16 row of `report/cost.md` is $0.7444 (the two reruns of both evals added about $0.005 together) because it also holds the snapshot-day evals. The up-front estimate was $0.6 to $0.8 (`docs/run-log.md`, Run 7).
- **Rate-limit incident:** with 3 workers (prefetch 4 each) the OpenAI rate limit was hit and **55 AI jobs were dead-lettered** (53 ExtractGraph, 2 EmbedChunks). I deleted those 55 `ai_dead_letters` rows by hand, ran one worker, and the reconciler re-queued them; all finished (`docs/run-log.md`, Run 7). The retries show in the cost.
- Cache hit ratio over the whole ledger: 13,064 of 21,396 calls (61.1 %). The fresh crawl re-used cached results for pages whose content had not changed; a clean cache ratio for the fresh run alone was not measured.

## 4. Ontology, extraction and the merge check

Ontology document: [graph/ontology.md](../graph/ontology.md) (definition and example per type). Summary after the Round 2 extension:

- Node types (6): Job, Company, Skill, Location, Category, Seniority.
- Edge types (7, plus one built from links): `POSTED_BY`, `REQUIRES_SKILL` (`kind`: required | nice_to_have), `LOCATED_IN`, `IN_CATEGORY`,
  `HAS_SENIORITY`, `PART_OF`, and since Round 2 `HAS_SALARY`; bonus `LINKS_TO` comes from the crawler's link table and is never model output.
- Extraction uses a strict JSON schema generated from the ontology (prompt `prompts/extract.v5.md`) and the output is validated again
  before storage (endpoint types, verbatim span). Every edge has at least one `kg_evidence` row (chunk, page version, URL, span).
- Entity resolution: rules `exact`, `suffix`, `alias`, `accent`; last resort `llm` (`prompts/merge.v1.md`), conservative, only for strict
  word-subset candidates. Every merge is a `kg_merge_log` row.
- Update flow: delete the evidence of the old version's chunks, re-extract, delete edges without evidence, then nodes without edges.

### The extension after the first eval

The first graph eval was poor (Recall@5 42.9 %, correctness 11.5 %, 50.0 % false refusals). `docs/graph-diagnosis.md` traced the
failures to causes in the ontology and extraction: facts that lived only on company pages (10 of 26 answerable questions), salary questions
the ontology could not carry (5 questions), and a retrieval bug where hub seeds filled the 30-fact budget (5 questions). One retrieval fix
(`GraphRanking.FairShare`, round-robin budget per seed) came first; then three ontology changes:

| Change | Rule |
|---|---|
| (a) Salary on Job | optional `min`, `max`, `currency`, `period`, stored as one `HAS_SALARY` self-edge; accepted only if the quote shows the amount |
| (b) Company headquarters | one edge from company pages, `Company -LOCATED_IN-> Location`, quote required; job counts and everything else are rejected |
| (c) Closed Seniority vocabulary | Junior, Mid, Senior, Lead (after the alias table); reason `seniority_not_in_vocabulary` |

Graph mode at each stage, one run each (`docs/graph-diagnosis.md`; the "snapshot final" row is `eval/results.graph.snapshot.json`, the last row is `eval/results.graph.json` of the fresh crawl):

| Stage | Recall@5 | Correct | Grounded | False refusals |
|---|---:|---:|---:|---:|
| First run | 42.9 % | 11.5 % | 46.2 % | 50.0 % |
| After the FairShare fix | 56.4 % | 23.1 % | 46.2 % | 50.0 % |
| After the ontology change (`extract.v5`) | 82.7 % | 46.2 % | 57.9 % | 26.9 % |
| Snapshot final run, restored database | 82.2 % | 50.0 % | 61.1 % | 30.8 % |
| **Fresh crawl, new question set** | 77.6 % | 42.3 % | 68.2 % | 15.4 % |

Per category, recall / correct, FairShare fix to ontology change (`docs/graph-diagnosis.md`): single-fact 60 / 20 to 100 / 60;
multi-source 36.1 / 0 to 91.7 / 16.7; multi-hop 56.3 / 25 to 50 / 50; listing 100 / 100 to 100 / 50.
Caveat: the gold set was edited between the Round 2 run and the snapshot final run, and **26 of the 30 questions were replaced for the fresh crawl** (section 5), so the last row is not like-for-like with any row above it: it says how the system does on a new data set and a new question set, not that it got worse or better.

Stored graph of the **snapshot** after `extract.v5` (`docs/graph-diagnosis.md`): nodes Skill 485, Company 145, Job 130, Location 94, Category 24, Seniority 4;
edges REQUIRES_SKILL 724, LOCATED_IN 292 (109 of them Company to Location), POSTED_BY 139, HAS_SALARY 63, HAS_SENIORITY 54, IN_CATEGORY 30
(1,302 in total; 1,406 before). Seniority nodes before: also Entry, Manager, Founding, Creative Strategist, Director, Commercial; now Senior 29,
Mid 14, Lead 6, Junior 5. 88 of the 99 weworkremotely company pages have at least one stored edge.

Stored graph of the **fresh database** (queried 2026-12-16 after indexing): nodes Skill 1,108, Job 492, Company 303, Location 169, Category 33, Seniority 4 (2,109 in total);
edges REQUIRES_SKILL 1,844, LINKS_TO 808, LOCATED_IN 687, POSTED_BY 407, HAS_SALARY 169, IN_CATEGORY 133, HAS_SENIORITY 113 (4,161 in total). This database holds the fresh pages **and** 202 older
snapshot pages that were not re-fetched, so these counts mix both. `kg_extraction_log`: 3,823 stored and 1,261 rejected chunk results over the whole database; the rejection reasons were not re-tabulated for the fresh pages.

Model proposals the validator rejected after `extract.v5` on the **snapshot** (`docs/graph-diagnosis.md`): on job pages `span_not_in_chunk` 265,
`unknown_node_ref` 64, `endpoint_types_not_allowed` 34, `invalid_json` 20, `salary_invalid` 7, `company_location_only_on_company_pages` 6,
`salary_not_in_span` 3, `seniority_not_in_vocabulary` 2; on company pages `unknown_node_ref` 137 and `span_not_in_chunk` 12.
Before the extension (`docs/run-log.md`, Run 5): job pages 1592 accepted, 422 rejected (20.9 %).
`extract.v4` made `unknown_node_ref` worse (29 to 593) and 0 of 325 company-page proposals were accepted; `extract.v5` brought it to 201.

Entity resolution on the fresh database: **87 merge decisions** in `kg_merge_log` (exact 64, alias 9, llm 14). A sample of 20 was hand-checked (below).
Snapshot (`docs/run-log.md`, Run 5, before the extension): **10 merge decisions** (8 `alias`, 2 `llm`: DACH-Raum to DACH, MS PowerPoint to
PowerPoint). The planned hand check of 20 merges was not possible because only 10 existed, and the 10 were not hand-graded.
**Hand check of 20 merges** (`eval/merge-check.md`, generator `scripts/merge-check.mjs`, seed 20261216, marked by hand). Only `Location` and `Skill` merges can be judged this way: the other 64 merges are `Job` nodes whose names carry listing-card text (the extraction does not clean job names) or nodes without stored evidence, and there are no Company or Category merges. 23 merges were eligible (Location 14, Skill 9); the assignment's 20 were drawn from them and all 20 were checked (12 Location, 8 Skill; 8 by the `alias` rule, 12 by the `llm` rule). **19 of 20 are correct (95 %), 1 is wrong.** The wrong one is row 3, Skill "SIEM" merged into "SIEM/SOAR" by the last-resort `llm` rule: the source span only mentions "SIEM/SOAR", and SIEM and SOAR are two different technologies, so this is an over-merge by the model. By rule: `alias` 8 of 8 correct, `llm` 11 of 12 correct. With 20 rows from 23 eligible merges this says little about the 64 job-node merges, which were not checked.
The update flow (testsite mutate, re-crawl, the answer changes) is shown in the video; exact before/after values are not stored in a result file.

## 5. Evaluation (30 questions)

`eval/questions.json`: 10 single-fact, 6 multi-source, 8 multi-hop, 2 listing, 4 unanswerable. **The set was rebuilt for the fresh crawl** (`scripts/eval-regenerate.mjs`, list in `eval/changed-questions.md`):
a question is kept only if every source page was re-fetched on 2026-12-16 and its expected values are in the stored chunk text. Of the 30 questions of the snapshot, **q10 was kept as it was, 2 (q04 and q12 of the snapshot, now q04 and q11) kept their wording with a new expected answer** because the live counts changed (q04 Coinbase: 41 jobs in the snapshot, 58 now), 23 answerable ones were replaced
because their source pages were not re-fetched (Arbeitnow job pages turn over fast), and the 4 unanswerable ones were kept. The replacements are built from templates (salary, city, posting date,
company page count, "other roles of the same company", "other companies in the same city", listing), so they are simpler and more uniform than the hand-written snapshot questions.
**Cross-site questions:** the assignment asks for multi-source questions that need two different sites. Only **one company, Acera, has pages re-fetched on 2026-12-16 on both sites** (We Work Remotely company page and two job pages; one Arbeitnow job page), so q12 and q13 (two We Work Remotely company-count comparisons) were replaced by two questions about Acera's DeFi Trader role that need both sites (q12: job count on We Work Remotely plus posting date on Arbeitnow; q13: salary on We Work Remotely plus location on Arbeitnow). The target was 3 cross-site questions; **only 2 could be built, both on the same company**. Companies that exist on both sites (ElevenLabs, Fivetran, Anthropic, Celonis) were not re-fetched on both sides today.
The snapshot questions and results stay in `eval/questions.snapshot.json` and `eval/results.*.snapshot.json`.
**Gold status: all 30 are "verified against stored chunks (auto)", none is human checked.** Metrics (`scripts/eval.mjs`, definitions in `eval/README.md`): Recall@5 of the expected pages (counted on the
first five retrieved chunks), correctness by an LLM judge (`prompts/judge.v1.md`, model `gpt-4o-mini`), groundedness (every claim supported by
the cited snippets), refusal rate on unanswerable questions. One run per mode (`eval/results.rag.json`, `eval/results.graph.json`, ran
2026-12-16); model answers are not deterministic.

False refusal = an answerable question that got "I can't find this" (26 answerable questions).

| Category | n | RAG recall | RAG correct | RAG false refusals | Graph recall | Graph correct | Graph false refusals |
|---|---:|---:|---:|---:|---:|---:|---:|
| single-fact | 10 | 100.0 % | 100.0 % | 0 of 10 | 80.0 % | 60.0 % | 2 of 10 |
| multi-source | 6 | 83.3 % | 66.7 % | 0 of 6 | 75.0 % | 33.3 % | 2 of 6 |
| multi-hop | 8 | 56.3 % | 12.5 % | 1 of 8 | 81.3 % | 12.5 % | 0 of 8 |
| listing | 2 | 41.7 % | 50.0 % | 1 of 2 | 58.3 % | 100.0 % | 0 of 2 |
| unanswerable (refusal rate) | 4 | | **75 % (3 of 4)** | | | 100 % (4 of 4) | |
| **All answerable (26)** | 26 | **78.2 %** | **61.5 %** (16 of 26) | **7.7 %** (2 of 26) | **77.6 %** | **42.3 %** (11 of 26) | **15.4 %** (4 of 26) |

Groundedness RAG / Graph: 68.0 % / 68.2 % overall; by category single-fact 100.0 / 87.5, multi-source 66.7 / 75.0, multi-hop 28.6 / 37.5,
listing 0.0 / 100.0.

Reading it: **RAG is ahead on single-fact (10 against 6 of 10 correct), multi-source (4 against 2 of 6) and overall (16 against 11 of 26)**, and has fewer false refusals (2 against 4).
Graph is ahead on listing (2 of 2 against 1 of 2, n = 2) and on multi-hop **recall** (81.3 % against 56.3 %), but **multi-hop correctness is a tie at 1 of 8**: in this run Graph does not win multi-hop on correctness.
Graph refuses all 4 unanswerable questions; **RAG answered one of them (q27)**, see failure 1. Graph refused 4 answerable questions (q01, q04, q11, q14); RAG refused 2 (q24, q25).
Count questions on company pages (q04, q08, q09, q11): RAG got 4 of 4 correct, Graph 0 of 4.
**Cross-site questions (q12, q13): both modes got both wrong** (failure 4); the two modes are tied at 0 of 2 there. A one-question difference is noise: n is small and each mode ran once.

Bonus comparisons: re-ranking (`Ai:RerankTop` 0 against a positive value): **not measured**; `Ai:RerankTop` is 0 (off) in `appsettings.json`, so both final runs used no re-ranking. Link edges (`Ai:GraphLinkEdges`):
**not measured as a comparison**: the fresh crawl filled `page_links`, so 808 `LINKS_TO` edges now exist, but no run was made with and without them.

### Four failures

**1. q27, RAG answered an unanswerable question with another company's facts** (source: `eval/results.rag.json`).
Question: "What is the company's parental leave policy at Exa?" (nothing about Exa's leave is in the data). RAG answered "Exa offers Paid Parental Leave (8 weeks) ... [1] [2]". Both citations are `weworkremotely.com/remote-jobs/mercer-advisors-tax-manager...`
pages, i.e. Mercer Advisors' policy attributed to Exa. The groundedness check passed ("All claims in the answer are supported by the snippets") because it checks the snippet against the claim, not whether the snippet is about the company asked about.
Graph mode refused it. Root cause: the nearest chunks by meaning are about parental leave, from any company; the distance threshold (`Ai:AskMaxDistance` 0.7) did not stop it. Limit, not fixed: no check that the cited page belongs to the entity in the question.

**2. q17, both modes said "no other roles" although the graph has them** (source: `eval/results.rag.json`, `eval/results.graph.json`, database).
"Which company posted the Senior Network Engineer role on Arbeitnow, and which other roles of that company are listed?" Gold: Companion Group Ltd; also Senior UI Engineer.
Both modes got the company right and then said no other roles are listed (RAG: "no additional positions mentioned"; Graph: "none specified"); judged wrong. The graph does hold `POSTED_BY` edges from both Senior Network Engineer and Senior UI Engineer to Companion Group Ltd,
so the fact was stored. Why graph mode (3 linked entities, 30 facts) did not return the second job was **not investigated**; one possibility is that the 30-fact budget was filled by other facts, which was not tested.
For RAG, the first five chunks came from the question's own page and another Senior Network Engineer page, so the second role was not in the context.

**3. q20, both modes took the salary of the wrong job of the right company** (source: `eval/results.rag.json`, `eval/results.graph.json`, database).
"Which company posted the Staff Applied AI Scientist role on Arbeitnow, and what salary does that same company's Director of Product role offer?" Gold: Taskray; 190.000 - 220.000 $.
RAG answered "$190K – $240K", Graph "190,000 - 240,000 USD"; both were judged wrong. Taskray's two stored pages differ: the Director of Product page says $190,000-220,000 (the gold value), the Staff Applied AI Scientist page says $190,000-240,000.
Both modes named Taskray correctly and then reported the range of the question's own role instead of the Director of Product role. RAG's top five chunks were the question's own page (`remote-staff-applied-ai-scientist-449442`) and two other applied-scientist pages, so the Director of Product page was not retrieved;
for Graph the cause was not investigated. Root cause for RAG (inference from the retrieved list): the question's own role dominates retrieval, and the second role in a "same company" question is not searched for separately.
In the graph there is no per-salary check that the `HAS_SALARY` edge belongs to the Director of Product job. Graph mode also false-refused a plain salary question (q01, "Data Analyst - Logistics" at All Your BI, expected 68.000 - 75.000 €) although the graph holds a `HAS_SALARY` edge of 68,000 to 75,000 EUR for that job; the cause was not investigated.

**4. q12 and q13, the two cross-site questions, both wrong in both modes** (source: `eval/results.rag.json`, `eval/results.graph.json`).
q12 "How many jobs does Acera have posted on We Work Remotely, and when was Acera's DeFi Trader role posted on Arbeitnow?" Gold: 2 jobs; posted 2026-12-04. RAG cited both sites (the We Work Remotely job page and the Arbeitnow page) and said the date is "unspecified" (judged wrong, not grounded); Graph said "6 jobs" and "posted 8 days ago", whose citations are all We Work Remotely pages (the count is wrong, and "8 days" is the relative age from the We Work Remotely listing, not the Arbeitnow date).
q13 "What salary range does We Work Remotely list for Acera's DeFi Trader role, and in which location is Acera's DeFi Trader role on Arbeitnow?" Gold: $50,000 - $74,999 USD; Remote. RAG answered only the location (remote) and no salary; Graph gave the right salary but named the company's headquarters address (Herzele) as the Arbeitnow location, which the judge marked wrong.
Root cause (inference, not tested): with one fact needed from each site, the first five chunks come mostly from one page, and the graph has no edge for "posting date" or for count of jobs per company, so the second half of each question is missed. Limit, not fixed.

## 6. API and UI delivered

| Endpoint | Purpose |
|---|---|
| `GET /api/v1/search/hybrid` | keyword + vector search over chunks, with scores |
| `POST /api/v1/ask` | `mode` = `rag` or `graph`; cited answer, retrieved sources, subgraph for graph mode |
| `GET /api/v1/graph/nodes/{id}/neighbors?depth=` | the subgraph around a node, evidence on every edge |
| `GET /api/v1/graph/search`, `/graph/stats`, `/graph/merges` (admin) | node search, counts, merge sample |
| `GET /api/v1/ai/usage` | cost ledger totals by purpose, model, day |
| `POST /api/v1/ai/reindex` (admin), `GET /api/v1/chunks?url=` | queue re-indexing; chunk ids of a page |
| `POST /api/v1/eval/judge`, `/eval/grounded` (admin) | judges used by the evaluation script |

UI: **Ask** page (RAG / GraphRAG toggle, numbered citations that open the source, subgraph and the evidence path for graph mode),
**Graph** page (node search and neighbourhood drawn with Cytoscape.js, click an edge for its source URLs and exact text), **AI cost** page.

## 7. Compliance and limitations

Remote OK was not crawled in the fresh run and is excluded from AI processing (`Ai:ExcludedSites`); We Work Remotely and Arbeitnow page text is sent to the model provider
for inference. `OPENAI_API_KEY` is read only from the process environment. The thresholds `Ai:AskMaxDistance` = 0.7 and
`Ai:GraphLinkMaxDistance` = 0.4 are starting guesses, not tuned; tokens for chunk sizing are estimated.

Limitations of the results above:

1. **Company pages carry no graph facts beyond a headquarters edge, and job counts are not extracted** (`docs/graph-diagnosis.md`, "not extracted by design"). On the 4 company-page count questions of this set (q04, q08, q09, q11) Graph mode was correct on 0 and RAG on 4.
2. **Seniority is the weakest extraction** on the snapshot (43.6 % of `HAS_SENIORITY` proposals rejected before the change, 67 of 123 after, `docs/graph-diagnosis.md`); not re-measured on the fresh pages.
3. **No gold answer is human checked.** 30 of 30 are checked by script only, which proves that the facts exist in the stored text, not that the question is well posed. The questions are template-built and uniform.
4. **Correctness is judged by an LLM** (`gpt-4o-mini`). The only human check is **9 of 10 agreement** on 10 RAG answers from the earlier snapshot run (`eval/handcheck.rag.md`, old questions); the one disagreement was a lenient judge (q15 of the snapshot).
   It was **not repeated on the fresh run** and no graph-mode answers were ever graded. n = 10 is too small for a reliable rate.
5. **Small n:** listing has 2 questions and unanswerable 4. One question moves a listing category by 50 points and unanswerable by 25.
6. **Single runs, no variance estimate**, and the fresh and snapshot results use different data and different questions, so they cannot be compared question by question.
7. **The database is the fresh crawl plus 202 older snapshot pages** (arbeitnow 105, weworkremotely 97) that were not re-fetched on 2026-12-16. The crawler does not mark pages it did not see as removed, so retrieval can return them; they may have been removed from the live sites since.
   The gold questions only use pages re-fetched on 2026-12-16. The crawl was capped (arbeitnow 160 pages, weworkremotely 140 pages), so it is a sample of each site, not a full copy, and listings change by the hour: a re-run of the crawl would give other pages.
8. **Duplicate header chunks** on weworkremotely company pages (section 2).
9. **Recall@5 for graph mode counts a page as found when one of its facts is retrieved** (`docs/graph-diagnosis.md`), so a question can have recall 1.0 and still be refused (q04 has recall 0 here, q01 recall 1.0 and refused).
10. **Cost figures come from placeholder prices** (section 3).
11. **Rate limiting:** running 3 workers at once exceeded the provider's rate limit and dead-lettered 55 AI jobs, which I re-queued by hand (section 3). Jobs that failed with the provider rate limit exhausted their retries and went to the dead-letter table; I did not add any adaptive back-off.
12. **Wrong-entity answers are not caught** by the groundedness check (failure 1).

## 8. What I would do next

1. Add a job-count property on Company and extract it from company pages. It targets the count questions where Graph got 0 of 4 correct (section 5).
2. Diversify RAG retrieval so the first five chunks cover several pages, search for the second role of a "same company" question separately (failures 2 and 3), and add an entity check to citations so another company's page cannot support an answer about Exa (failure 1).
3. Find out why graph mode returned no second role for q17 and refused q01 although the edges exist (fact budget, seed linking); neither was investigated.
4. Hand check the 30 auto-verified gold answers (list in `eval/changed-questions.md`), and grade a fresh sample from this run in both modes to re-measure the judge (the 10 graded so far are RAG only and from the snapshot run).
5. Repeat each eval several times to get a variance per question.
6. Mark pages that a full crawl did not see as removed, so the 202 old pages stop competing with the fresh ones; add an adaptive back-off when the model provider rate limit is hit.
7. Run the missing chunking comparison (`structure` against `sentence-window`) and the two bonus comparisons, each needs two runs.
8. Store the quoted span of rejected proposals in `kg_extraction_log`, so the `span_not_in_chunk` rejections can be inspected.

## 9. Video

At most 10 minutes: a single-fact, a multi-source and a multi-hop question with working citations, an unanswerable question refused,
a changed page updating the answer, the graph view, and the evaluation results. Outline: [docs/report/video-outline.md](../docs/report/video-outline.md). Link (one video): [https://drive.google.com/file/d/1iguzrO6ekSqSv4i1bnkfzcp2U_8lzgX3/view](https://drive.google.com/file/d/1iguzrO6ekSqSv4i1bnkfzcp2U_8lzgX3/view?usp=sharing). The narration ends early: the microphone stopped in the last minute of the recording.
