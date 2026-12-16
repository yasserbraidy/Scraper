# Phase 2 report: RAG and GraphRAG (Track 1)

Track declared: **Track 1, GraphRAG**. Bonus: re-ranking and link-table edges are implemented but **not measured** (section 5).

> How to read this file: every number comes from `eval/results.rag.json`, `eval/results.graph.json`, `report/cost.md`,
> `docs/graph-diagnosis.md` or `docs/run-log.md`; each analysis names its source file. Where nothing was measured, the text says
> "not measured" instead of a number. Sections follow the five items the PDF asks for.

## 0. State of the evidence

| Item | Status |
|---|---|
| Unit tests | 263 .NET unit tests passed at the last ontology change (`docs/graph-diagnosis.md`); `node --test scripts/*.test.mjs`: 25 passed (`docs/run-log.md`, Run 2) and again for the final eval commit. Client checks: not rerun for this report |
| Indexing of the crawled pages | done: 1704 chunks, 882 graph nodes, 1302 edges in the restored database (`docs/run-log.md`, Run 6) |
| Real model calls (embedding, extraction, answer, judge) | done: 5498 paid calls, $1.20 in total (`report/cost.md`) |
| Final eval | both modes run once on the restored database: `eval/results.rag.json`, `eval/results.graph.json`, `eval/results.json` |
| Gold answers | 6 are `human checked` (q01, q03, q07, q12, q21, q25); 24 are `verified against stored chunks (auto)`: a script compared each expected answer with the current `page_chunks` text, no person did (`eval/README.md`) |
| Judge against a human | **9 of 10 agree (90 %)** on 10 RAG answers hand-graded in `eval/handcheck.rag.md`; the one disagreement is q15 (judge correct, human wrong). The 10 answers are from an earlier run than the final eval, not from it |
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
Alternative not used: a separate vector database (`docker-compose.yml` has none).

**Choice: `structure`. The comparison with `sentence-window` was not run**, so there is no measured Recall@5, correctness or
latency for `sentence-window`, and no claim that `structure` is better. All results in this report use `structure`
(1704 chunks, `docs/run-log.md` Run 6). What the results show for it: RAG Recall@5 is 100.0 % on the 10 single-fact questions and
87.4 % overall (`eval/results.rag.json`). The reason for the choice is a design reason, not a measured one: a chunk keeps its heading
path, and `kg_evidence` and the citations point at chunks.

Known defect of this setting: `weworkremotely.com/company/...` pages store their header block twice. For
Anthropic, chunks 1 and 2 reappear as chunks 3 and 4 (the same for Coinbase and Databricks), observed in `page_chunks` of the
restored database. It adds duplicate hits to retrieval; it does not change the facts on the page.

## 3. Models, alternatives and cost

Configured (`appsettings.json`, section `Ai`; **placeholder prices until confirmed against an OpenAI account**; the cost in
`report/cost.md` is computed by the app at these prices, it is not read from an invoice):

| Role | Model | Price per 1M tokens (in / out) |
|---|---|---|
| Embedding | `text-embedding-3-small`, 1536 dimensions | $0.02 / $0 |
| Answer, extraction, judge | `gpt-4o-mini` | $0.15 / $0.60 |

The ledger records the model name the API returns (`report/cost.md`, "By model"): chat calls appear as `gpt-4o-mini-2024-07-18`
(4856 calls, none from cache, $1.20); 5490 further rows appear under `gpt-4o-mini` (5478 cache hits; the other 12 are not cache hits and cost
$0.0000, not investigated); embeddings as `text-embedding-3-small` (5604 calls, 4974 cache hits, so 630 paid, $0.0047). Paid calls:
4856 + 12 + 630 = 5498, the same total as the purpose table below. Monthly budget guard `Ai:MonthlyBudgetUsd` = 10;
300 requests per minute shared by all workers; `Ai:ExcludedSites` = `remoteok`.

**Alternatives: none was run.** No other model was tried for any role, so there is no measured reason for or against one.

### Cost (`report/cost.md`)

| Purpose | Calls | Cache hits | Cost (USD) |
|---|---:|---:|---:|
| Extract (ExtractGraph) | 9542 | 5280 | $1.09 |
| Ask (answers and re-ranking) | 450 | 220 | $0.0920 |
| Judge (judge, groundedness, merge check) | 474 | 62 | $0.0210 |
| Index (EmbedChunks, node embeddings) | 5484 | 4890 | $0.0047 |
| **Total** | 15950 (5498 paid) | 10452 (65.5 %) | **$1.20** |

- **Total project spend including indexing is $1.20, which is above the 1 USD cap.** It crossed 1 USD during the ontology
  re-extraction in Round 2 (ledger $0.3034 to $1.1719, `docs/graph-diagnosis.md`). That task ran under a per-task stop of
  "total + $1.00" (`docs/run-log.md`, Run 5; `docs/graph-diagnosis.md`) and cost $0.8685, so the per-task limit held and the cumulative figure did not.
- Where the $1.20 went (`docs/run-log.md`, `docs/graph-diagnosis.md`): first indexing and evals $0.2897; retrieval fix and
  diagnosis $0.0137; Round 2 re-extraction $0.8685 (`extract.v4` about $0.37, `extract.v5` about $0.47); final evals $0.0316
  (the 2026-12-16 row of `report/cost.md`).
- **The final eval run cost about $0.03** for both modes together.
- Cache hit ratio over the whole ledger: 10452 of 15950 calls (65.5 %). A clean second-index-run ratio was not measured; in Run 3 the
  chunks and embeddings of the 20-page pilot were cache hits (125 / 125 unchanged, `docs/run-log.md`).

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

Graph mode at each stage, one run each (`docs/graph-diagnosis.md`; the last row is `eval/results.graph.json`):

| Stage | Recall@5 | Correct | Grounded | False refusals |
|---|---:|---:|---:|---:|
| First run | 42.9 % | 11.5 % | 46.2 % | 50.0 % |
| After the FairShare fix | 56.4 % | 23.1 % | 46.2 % | 50.0 % |
| After the ontology change (`extract.v5`) | 82.7 % | 46.2 % | 57.9 % | 26.9 % |
| Final run, restored database | 82.2 % | 50.0 % | 61.1 % | 30.8 % |

Per category, recall / correct, FairShare fix to ontology change (`docs/graph-diagnosis.md`): single-fact 60 / 20 to 100 / 60;
multi-source 36.1 / 0 to 91.7 / 16.7; multi-hop 56.3 / 25 to 50 / 50; listing 100 / 100 to 100 / 50.
Caveat: the gold set was edited between the Round 2 run and the final run (q13, q17, q19, q20, q23, q25, q27, q28 and the status
labels, see `eval/questions.json` history), so the last row is not like-for-like with the rows above it.

Stored graph after `extract.v5` (`docs/graph-diagnosis.md`): nodes Skill 485, Company 145, Job 130, Location 94, Category 24, Seniority 4;
edges REQUIRES_SKILL 724, LOCATED_IN 292 (109 of them Company to Location), POSTED_BY 139, HAS_SALARY 63, HAS_SENIORITY 54, IN_CATEGORY 30
(1,302 in total; 1,406 before). Seniority nodes before: also Entry, Manager, Founding, Creative Strategist, Director, Commercial; now Senior 29,
Mid 14, Lead 6, Junior 5. 88 of the 99 weworkremotely company pages have at least one stored edge.

Model proposals the validator rejected after `extract.v5` (`docs/graph-diagnosis.md`): on job pages `span_not_in_chunk` 265,
`unknown_node_ref` 64, `endpoint_types_not_allowed` 34, `invalid_json` 20, `salary_invalid` 7, `company_location_only_on_company_pages` 6,
`salary_not_in_span` 3, `seniority_not_in_vocabulary` 2; on company pages `unknown_node_ref` 137 and `span_not_in_chunk` 12.
Before the extension (`docs/run-log.md`, Run 5): job pages 1592 accepted, 422 rejected (20.9 %).
`extract.v4` made `unknown_node_ref` worse (29 to 593) and 0 of 325 company-page proposals were accepted; `extract.v5` brought it to 201.

Entity resolution (`docs/run-log.md`, Run 5, before the extension): **10 merge decisions** (8 `alias`, 2 `llm`: DACH-Raum to DACH, MS PowerPoint to
PowerPoint). The planned hand check of 20 merges was not possible because only 10 existed, and the 10 were not hand-graded.
Merge counts after Round 2: not recorded. Update-flow demonstration (change a page, re-crawl, answer and graph change): not recorded in any
result file.

## 5. Evaluation (30 questions)

`eval/questions.json`: 10 single-fact, 6 multi-source, 8 multi-hop, 2 listing, 4 unanswerable. Gold status: 6 human checked, 24 verified
against stored chunks by script. Metrics (`scripts/eval.mjs`, definitions in `eval/README.md`): Recall@5 of the expected pages (counted on the
first five retrieved chunks), correctness by an LLM judge (`prompts/judge.v1.md`, model `gpt-4o-mini`), groundedness (every claim supported by
the cited snippets), refusal rate on unanswerable questions. One run per mode (`eval/results.rag.json`, `eval/results.graph.json`, ran
2026-12-16); model answers are not deterministic.

False refusal = an answerable question that got "I can't find this" (26 answerable questions).

| Category | n | RAG recall | RAG correct | RAG false refusals | Graph recall | Graph correct | Graph false refusals |
|---|---:|---:|---:|---:|---:|---:|---:|
| single-fact | 10 | 100.0 % | 80.0 % | 1 of 10 | 100.0 % | 60.0 % | 2 of 10 |
| multi-source | 6 | 94.4 % | 50.0 % | 1 of 6 | 91.7 % | 16.7 % | 3 of 6 |
| multi-hop | 8 | 70.8 % | 37.5 % | 1 of 8 | 51.0 % | 50.0 % | 3 of 8 |
| listing | 2 | 70.0 % | 0.0 % | 0 of 2 | 90.0 % | 100.0 % | 0 of 2 |
| unanswerable (refusal rate) | 4 | | 100 % (4 of 4) | | | 100 % (4 of 4) | |
| **All answerable (26)** | 26 | **87.4 %** | **53.8 %** (14 of 26) | **11.5 %** (3 of 26) | **82.2 %** | **50.0 %** (13 of 26) | **30.8 %** (8 of 26) |

Groundedness RAG / Graph: 56.5 % / 61.1 % overall; by category single-fact 88.9 / 75.0, multi-source 60.0 / 66.7, multi-hop 14.3 / 40.0,
listing 50.0 / 50.0.

Reading it: RAG is ahead on single-fact and multi-source; Graph is level or ahead on multi-hop (4 of 8 against 3 of 8, a one-question
difference) and listing (2 of 2 against 0 of 2, n = 2). Graph refuses 8 answerable questions (q03, q04, q11, q12, q15, q18, q19, q22);
RAG refuses 3 (q08, q16, q18).

Bonus comparisons: re-ranking (`Ai:RerankTop` 0 against a positive value): **not measured**; `Ai:RerankTop` is 0 (off) in `appsettings.json`, so both final runs used no re-ranking. Link edges (`Ai:GraphLinkEdges`):
**not measured**, `page_links` is empty in the sample export, so `LINKS_TO` edges do not exist (`docs/run-log.md`, Runs 2 to 5).

### Three failures

**1. q17, RAG made up roles** (source: `eval/results.rag.json`, `eval/results.graph.json`, `docs/graph-diagnosis.md`).
Question: "Which company posted the Detection Engineer role on Arbeitnow, and which other roles of that company are listed?" Gold: Artemis plus
Security Research Engineer, Senior Account Executive (Enterprise), Technology Alliances Manager. RAG answered "Artemis ... Other roles
listed for Artemis include positions for software engineers and AI researchers [2]". Neither is an Artemis role in the gold set. Judged wrong
and not grounded ("The snippets do not explicitly state the claims made in the answer"). Recall 0.25: the first five retrieved chunks were all
from the Detection Engineer page, so one of the four expected pages is in the top five. GraphRAG answered Artemis plus Security Research Engineer and
Senior Account Executive (Enterprise), cited three pages, and was judged correct; it left out Technology Alliances Manager, which the judge did not penalise.
Its recall is also 0.25 because Recall@5 reads the first five retrieved chunks, not the citations. Root cause (an inference from the retrieved
list, not tested): the hybrid top five is filled by one page, so "other roles of the same company" is answered without the other pages and the
model fills the gap. Limit, not fixed: no per-page diversity in RAG retrieval. In `docs/graph-diagnosis.md` this question was wrong in graph mode
before the ontology change and correct after.

**2. q03 and q04, GraphRAG false refusals on company pages** (source: `eval/results.graph.json`, `eval/results.rag.json`, `docs/graph-diagnosis.md`).
"How many jobs does Anthropic / Coinbase have posted on We Work Remotely?" (gold 19 and 41). RAG answered both correctly (19 and 41, grounded, cited the
company page). GraphRAG answered "I can't find this in the crawled job postings." for both (retrieval `graph:1-entities`) although its Recall@5 is 1.0.
Root cause: job counts are not in the ontology on purpose; company pages only yield a headquarters edge since Round 2
(`docs/graph-diagnosis.md`: "not extracted by design"). The company page is counted as found when one of its facts is retrieved, but the
count is not among the facts, so the model refuses. The same cause covers the eight count questions q03, q04, q09, q11, q12, q15, q16, q18: GraphRAG
refused six (q03, q04, q11, q12, q15, q18), answered two (q09, q16) and got none correct; RAG answered six and got five correct. Limit, not fixed: needs an
ontology decision (a count property on Company).
Side finding from the same table: q22 was refused by GraphRAG in the final run (`graph:3-entities`, recall 0) although `docs/graph-diagnosis.md` lists it as
becoming correct after the ontology change, so single-question results move between runs.

**3. q20, RAG named the wrong company** (source: `eval/results.rag.json`, `eval/results.graph.json`, `docs/graph-diagnosis.md`).
"Which company posted the Fraud Prevention Engineer role in Hamburg, and which other companies have a Hamburg role on Arbeitnow in the crawled data?" Gold:
adjoe; ACCELERATED (Optimizer, QA Specialist / QA Engineer) and BSI Software (Werkstudent Marketing). RAG answered adjoe correctly and "Other companies
with Hamburg roles include Camunda [2]". The judge: "incorrectly lists Camunda instead of the expected companies"; not grounded. Its first five chunks were the adjoe page three
times, a Camunda Senior Software Engineer page and a 6sense page; none of the other three gold pages (the two ACCELERATED roles and BSI Software) was among them (recall 0.25). GraphRAG named bsi-software and
accelerated, cited all three gold pages, and was judged correct (recall 1.0). Root cause (inference): keyword and vector similarity rank the question's own page
first and then pages that are close in meaning, not pages that share a location; the graph links jobs through the Hamburg location node. Limit: RAG has no way to
enumerate "all jobs in a location". Earlier wording note: `docs/graph-diagnosis.md` recorded this question as wrong in graph mode and called it ambiguous
("that kind of company"); the question and gold answer were reworded afterwards, which is why graph mode is correct here.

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

Remote OK is excluded from AI processing (`Ai:ExcludedSites`); We Work Remotely and Arbeitnow page text is sent to the model provider
for inference. `OPENAI_API_KEY` is read only from the process environment. The thresholds `Ai:AskMaxDistance` = 0.7 and
`Ai:GraphLinkMaxDistance` = 0.4 are starting guesses, not tuned; tokens for chunk sizing are estimated.

Limitations of the results above:

1. **Company pages carry no graph facts beyond a headquarters edge.** 8 distinct weworkremotely company pages feed 10 gold questions
   (`eval/questions.json`; `docs/run-log.md` Run 5 counted 8 of 34 source URLs, now 8 of 40). Graph mode refused six of the eight job-count questions (section 5).
2. **Job counts are not extracted** (`docs/graph-diagnosis.md`, "not extracted by design").
3. **Seniority is the weakest extraction.** 43.6 % of `HAS_SENIORITY` proposals were rejected before the change (68 of 156, Run 5) and 67 of 123 after (`docs/graph-diagnosis.md`);
   stored Seniority edges fell from 88 to 56 on job pages. Why stored proposals fell for every edge type was not investigated.
4. **Gold answers are only partly human checked:** 6 of 30. The other 24 were compared with the stored text by a script, which checks that the facts exist, not that the
   question is well posed (q13, q19, q20 and q23 needed rewording after that kind of check).
5. **Correctness is judged by an LLM** (`gpt-4o-mini`). Against a human grade the judge agreed on **9 of 10 answers (90 %)** (`eval/handcheck.rag.md`: 10 RAG answers,
   hand-graded; they come from an earlier run than the final eval, and q13 and q20 show the old question wording). The one disagreement is **q15: the judge was too lenient**.
   The answer gave Grafana Labs 28 and Docker 6 but no total, and the judge said it "includes ... the total"; the human graded it wrong. The judge never marked a human-correct
   answer wrong in this sample (3 of 3 correct agreed; 6 of 7 wrong agreed). n = 10 is too small for a reliable rate, and no graph-mode answers were graded. The judge also accepted
   the q17 graph answer in the final run although Technology Alliances Manager was missing.
6. **Small n:** listing has 2 questions and unanswerable 4. One question moves a listing category by 50 points.
7. **Single runs, no variance estimate.** `docs/graph-diagnosis.md` observed RAG correctness moving from 57.7 % to 65.4 % with no code change; treat a one-question difference as noise.
8. **The sources are a snapshot.** The data is the Phase 1 sample export (`docs/sample-data/*.ndjson`, `docs/run-log.md`), not a live crawl. Some postings have since been removed
   from the live sites, so the gold answers describe the snapshot, not the sites today.
9. **Duplicate header chunks** on weworkremotely company pages (section 2).
10. **Stale chunk ids:** none of the 230 `chunkId` values in `eval/questions.json` existed in the restored database; the 8 questions edited last carry current ids, the other 22 still carry old ones.
    The eval scripts read source URLs, not chunk ids, so scores are not affected.
11. **Recall@5 for graph mode counts a page as found when one of its facts is retrieved** (`docs/graph-diagnosis.md`), so q03 and q04 have recall 1.0 and are still refused.
12. **Cost figures come from placeholder prices** (section 3).

## 8. What I would do next

1. Add a job-count property on Company and extract it from company pages. It targets the 8 count questions where Graph got 0 correct (section 5, failure 2).
2. Diversify RAG retrieval so the first five chunks cover several pages (q17, q20: one page filled the top five).
3. Run the missing chunking comparison (`structure` against `sentence-window`) and the two bonus comparisons, each needs two runs.
4. Hand check the 24 auto-verified gold answers, and grade a fresh sample from the final run in both modes to re-measure the judge (the 10 graded so far are RAG only and from an earlier run).
5. Repeat each eval several times to get a variance per question (q22 changed between runs).
6. Re-crawl the two sites to refresh the snapshot, then re-resolve chunk ids with `scripts/eval-resolve-chunks.mjs` for all 30 questions.
7. Store the quoted span of rejected proposals in `kg_extraction_log`; today the 265 `span_not_in_chunk` rejections cannot be inspected.

## 9. Video

At most 10 minutes: a single-fact, a multi-source and a multi-hop question with working citations, an unanswerable question refused,
a changed page updating the answer, the graph view, and the evaluation results. Outline: [docs/report/video-outline.md](../docs/report/video-outline.md). Link: not recorded yet.
