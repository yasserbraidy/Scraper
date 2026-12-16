# Run log: pipeline run

Only what was observed. No credential was read, printed or written; `.env` was not opened.

## Result: stopped at step 2, nothing to index

The database holds **no job-board pages**, so there is nothing for the AI pipeline to chunk, embed or extract. Steps 3 to 5 were not run.

## Commands and observations

| # | Command | Observation |
|---|---|---|
| 0 | read `.claude/settings.json` | denied only `Read(./.env)` and `Read(**/.env)`; no Bash rules |
| 0 | edited `.claude/settings.json` | added Bash deny rules for `cat`, `grep`, `head`, `tail`, `less`, `more`, `sed`, `awk`, `cp`, `source`, `.` on `.env`, plus `printenv`, `env` and `echo` of two secret variable names. The rules take effect when the settings are reloaded |
| 1 | `docker compose up -d` | all containers already running; migrator exited 0 |
| 1 | `docker compose ps` | api, worker, testsite up; postgres, rabbitmq, redis healthy (up 29 minutes) |
| 1 | `curl localhost:8080/health` | HTTP 200 |
| 2 | row counts in PostgreSQL | `page_chunks` 0, `chunk_embeddings` 0, `kg_node` 0, `kg_edge` 0, `ai_usage` 0, `ai_dead_letters` 0, `kg_extraction_log` empty |
| 2 | `rabbitmqctl list_queues` | `ai.jobs` 0 messages, 1 consumer; crawl queues 0 messages |
| 2 | worker log, last 30 minutes | no errors or warnings; the worker reports consuming `ai.jobs` |
| 2 | `pages` by site | `bookhaven-catalog` 736, `bookhaven-js` 161, `bookhaven-static` 211, `chaos-lab` 4 (all Active, 1112 in total); **none** from `weworkremotely` or `arbeitnow` |
| 2 | `crawls` | 4, all Completed; `dead_letter_jobs` 2 (Phase 1 crawl dead letters, not AI jobs) |

## Why nothing is indexed

- The Phase 1 data in this database is from the local test sites (`bookhaven-*`, `chaos-lab`). The AI indexing policy only accepts pages of sites in the catalog that are not excluded and that look like detail pages, so the reconciler (every minute, pages older than 5 minutes) found nothing to queue.
- The 30 questions in `eval/questions.json` are about job postings from We Work Remotely and Arbeitnow. Those sites have not been crawled in this database.
- No model call was made, so the cost ledger is empty: **total cost $0**.

## Not run

`eval-resolve-chunks.mjs`, `eval.mjs --mode rag`, `eval.mjs --mode graph`, `cost-report.mjs`, `scripts/dump-db.sh`. `eval/results.json`, `report/cost.md` and `db/dump.sql` were not produced by this run. An earlier `db/dump.sql` (crawl data only, empty AI tables) exists untracked and is not committed.

## Decision needed

Crawling We Work Remotely and Arbeitnow means requests to those third-party sites (`node --env-file=.env scripts/crawl.mjs <site> [maxPages]`), then the AI pipeline starts by itself. I did not do it because it was not in the steps.

Duration of this run: about 2 minutes. Suspicious: nothing else observed.

---

# Run 2: sample import, pilot of 20 pages, safety gate tripped

Data source: **the Phase 1 sample export** (`docs/sample-data/*.ndjson`), loaded with `scripts/import-sample.mjs`, not a live crawl.
`page_links` is **empty** because the export has no links, so the bonus **`LINKS_TO` edges were not measured**.
All results of this run are **smoke test, not final** (the gold answers are not human-checked).

## Commands and observations

| # | Command | Observation |
|---|---|---|
| 1 | `node --test scripts/*.test.mjs` | 25 pass, 0 fail (importer tests included) |
| 2 | `dotnet build Scraper.slnx`, `dotnet test tests/Scraper.UnitTests` | 0 errors; 217 passed |
| 3 | `node scripts/import-sample.mjs --dry-run` | 360 pages, 422 versions: weworkremotely 120/160, arbeitnow 120/131, remoteok 120/131; indexable 110 / 119 / 112 |
| 4 | `node scripts/import-sample.mjs --sites weworkremotely,arbeitnow --pilot 20` | `pages 1112 -> 1132`, `page_versions 1112 -> 1141` (10 + 10 pages; 29 versions) |
| 5 | same command again | `pages 1132 -> 1132`, `page_versions 1141 -> 1141` (idempotent) |
| 6 | wait about 2.5 minutes, gate query | see below |
| 7 | `docker compose stop worker` | stopped to prevent the reconciler requeueing the failed extraction every minute |

The url hash rule (sha256 of the URL) was checked against an existing row. The full 360-page import has **not** been run; only the 20-page pilot.

## Gate result (about 3 minutes after the pilot import)

| Check | Observed | Gate |
|---|---|---|
| pages with chunks / chunks / embeddings | 20 / 125 / 125 | |
| `kg_node`, `kg_edge`, `kg_evidence` | 0, 0, 0 | **zero edges: tripped** |
| `ai_dead_letters` | 13, all `ExtractGraph` | **tripped** |
| `kg_extraction_log` | 38 stored, 25 rejected (25 of 63 = 40%) | **above 10%: tripped** |
| recorded cost in `ai_usage` | $0.0003 (see the cost finding) | not trustworthy |
| `ai_usage` calls | 459, of which 339 cache hits | |

## Causes found (read-only; nothing was changed or retried)

1. **Dead letters, zero edges.** The 13 dead letters are all `InvalidOperationException: The configured execution strategy 'NpgsqlRetryingExecutionStrategy' does not support user-initiated transactions`. `GraphRepository.ApplyVersionAsync` opens its own transaction, which the retrying execution strategy forbids, so no graph write has ever succeeded in the compose stack. My earlier throwaway database tests did not catch it because they built the context without the retrying strategy.
2. **The worker container runs an old image.** The rejections name `HQ_IN` edges and `Company -> Category` endpoints, which belong to the ontology before the approved one. The image was last built before the ontology commit. A rebuild is needed.
3. **Cost is recorded as zero for chat calls.** `AiGateway` prices a call by the model name in the response (`gpt-4o-mini-2024-07-18`), which has no configured price, so the call is logged with zero cost and a warning. In `ai_usage`: embeddings 21 calls, 14,646 input tokens; chat 99 paid calls, 55,265 input and 8,662 output tokens (plus 339 cache hits). Only the embedding cost ($0.0003) was recorded. At the placeholder prices the chat calls would be roughly $0.01 to $0.06 (an estimate, not a measurement). Money spent so far is well under the $2 gate, but the gate cannot be enforced while chat cost reads zero.
4. **Possible, not confirmed:** one 22P02 `invalid input syntax for type json` was logged when storing a cache entry (`ai_cache.payload` is `jsonb`). A model reply that is not valid JSON would cause it.

## State left

Worker stopped. 20 pilot pages imported and chunked (125 chunks, 125 embeddings). Nothing committed from the database. Steps 3 to 5 of the pipeline were **not** run: no `eval-resolve-chunks`, no eval runs, no cost report, no dump.

---

# Run 3: after the four fixes, same 20-page pilot, gate tripped again

Data: Phase 1 sample export (20 pages: 10 weworkremotely, 10 arbeitnow); `page_links` empty, `LINKS_TO` not measured. **Smoke test, not final.**

| # | Command | Observation |
|---|---|---|
| 1 | `dotnet test` after the fixes | 221 passed (4 new); `dotnet format` clean; build 0 errors |
| 2 | throwaway database test with `EnableRetryOnFailure(3)` (the production setting): `ApplyVersionAsync` with one edge, `PruneAsync`, cache write of a cut-off reply | passed; test file deleted, container removed |
| 3 | `docker compose up -d --build` | all services up, `/health` 200, new worker image |
| 4 | `node --env-file=.env scripts/reindex.mjs` | `Queued 20 page versions.` |
| 5 | wait 3 minutes, gate query | below |
| 6 | `docker compose stop worker` | stopped again (gate tripped) |

## Result after about 3 minutes

| Check | Observed |
|---|---|
| chunks / embeddings | 125 / 125 (unchanged; chunks and embeddings were cache hits) |
| `kg_node` / `kg_edge` / `kg_evidence` | 62 / 73 / 110 (was 0 / 0 / 0): graph writes work |
| nodes by type | Skill 32, Job 9, Location 7, Category 6, Company 5, Seniority 3 |
| edges by type | REQUIRES_SKILL 34, LOCATED_IN 16, POSTED_BY 9, HAS_SENIORITY 8, IN_CATEGORY 6 |
| `ai_dead_letters` | 14: the 13 old ones (the transaction bug, before the fix) plus **1 new**: `ExtractGraph`, "The model request timed out" (5 attempts) |
| `ai_usage` cost now recorded | $0.0208 in total: chat calls priced correctly (197 paid calls, 136,330 input and 22,560 output tokens = $0.0205), embeddings $0.0003 (155 calls, 125 cache hits) |
| `kg_extraction_log` | 114 stored, 160 rejected |

Gate: **tripped** by the new dead letter (a timeout, not a code error) and by the rejection count. Cost is far below $2.

## Why so many rejections (read-only)

- 128 of the 160 rejections are on the **Company profile pages** (`/company/...`), 10 of the 20 pilot pages. The page node is a Company there, and the model proposes `PAGE -LOCATED_IN-> Location`, `PAGE -POSTED_BY-> Company` and similar. The approved ontology has no edge that starts at a Company, so the validator correctly rejects them. The prompt only describes edges from a Job.
- On job pages: 32 rejections, of which 23 are `span_not_in_chunk` (the quoted span is not verbatim in the chunk), 5 `unknown_node_ref`, 4 `endpoint_types_not_allowed`.
- The "rejected / total" figure mixes units: a "stored" log row is one chunk, a "rejected" row is one rejected edge. It is not a per-call failure rate.
- Stored results so far come mostly from job pages (46 stored vs 32 rejected log rows) and from company pages (68 stored, 128 rejected).

## State left

Worker stopped. Nothing from steps 3 to 5 of the pipeline was run (no eval, cost report or dump). The full 360-page import has not been run.

---

# Run 4: company pages skipped, bounded retries, fixed gate metric

Data: Phase 1 sample export (`docs/sample-data/*.ndjson`); `page_links` is empty (the export has no links), so the `LINKS_TO` bonus was **not measured**. **Smoke test, not final** (gold answers are not human-checked).

## Changes made before the run (commit `5269fad`)

- Company profile pages (`/company/...`) are not sent to the model. `kg_extraction_log` gets a `skipped` row with the reason and the page URL. They remain searchable by RAG.
- `Ai:RequestTimeoutSeconds` 60 -> 120 and `Ai:MaxAttempts` 5 -> 3 (exponential backoff unchanged). The reconciler no longer queues a job that sits in `ai_dead_letters` with status Dead, so retries cannot loop.
- Span check unchanged in behaviour: exact match after whitespace and case normalisation only. New tests cover accepted variants (case, extra spaces, newlines, tabs) and rejected ones (different word, changed punctuation, paraphrase, title text, empty span).
- Prompt `extract.v3`: a span must come from the text after "Text:"; the page title and section line are context, not evidence.
- Gate metric (`scripts/pipeline-gate.sh`, `scripts/pipeline-gate.sql`): rejected model edge proposals / (rejected + accepted) on **job pages only**, dead letters created **after the run start**, cost since the run start.
- `dotnet build` 0 errors, `dotnet test` 234 passed.

## The 13 old dead letters (transaction bug), cleared once

All `ExtractGraph`, 5 attempts, error `InvalidOperationException: The configured execution strategy 'NpgsqlRetryingExecutionStrategy' does not support user-initiated transactions`. Job keys:
d53a3d49..., 6d7cb417..., 130333ec..., a3639a1e..., fa464dcc..., c99f9c86..., 9269a0fa..., fe3432af..., f0a3d23f..., b7f5424a..., afcca800..., 1d87497c..., df52a92d... (key prefix `ExtractGraph:<page version id without dashes>`).
The timeout dead letter from run 3 (`ExtractGraph:fc684a2e...`, "The model request timed out") was cleared with them. Total 14 rows deleted once; those 20 pilot page versions were requeued once by `reindex.mjs`.

## Commands and observations

| # | Command | Observation |
|---|---|---|
| 1 | `docker compose up -d --build` | api and worker rebuilt, health 200 |
| 2 | `node --env-file=.env scripts/reindex.mjs` (run start 2026-12-15T19:44:09Z) | `Queued 20 page versions.` |
| 3 | wait 200 s, `scripts/pipeline-gate.sh` | **GATE PASS** (table below) |
| 4 | `node scripts/import-sample.mjs` (full sample, one transaction) | pages 1132 -> 1472 (+340), page_versions 1141 -> 1534 (+393); the 20 pilot pages and their 28 versions were already there |
| 5 | verification SQL | below |
| 6 | wait 240 s, gate again | **GATE FAIL**; `docker compose stop worker` |

### Gate on the 20-page pilot (10 job pages, 10 company pages)

| Metric | Observed |
|---|---|
| company pages skipped (no model call) | 10 |
| chunks / embeddings | 125 / 125 |
| kg_node / kg_edge / kg_evidence | 104 / 114 / 167 |
| job-page proposals: rejected / accepted | 14 / 147, **rate 8.7 %** |
| new dead letters since the run start | 0 |
| cost since the run start | $0.01526 |

### Import verification (full sample)

| Site | Pages | Versions | Active | With current version |
|---|---|---|---|---|
| weworkremotely | 120 | 160 | 120 | 120 |
| arbeitnow | 120 | 131 | 120 | 120 |
| remoteok | 120 | 131 | 120 | 120 |
| bookhaven-catalog / -js / -static / chaos-lab | 736 / 161 / 211 / 4 | unchanged (736 / 161 / 211 / 4) | all | all |

- The 34 distinct source URLs of `eval/questions.json`: **34 found, 34 Active with an existing current version**.
- Pages with a dangling `current_version_id`: 0. Pages with more than one version: 30. Imported pages whose `current_version_no` is not the highest version number: 0. Existing Phase 1 rows were not modified.

### Gate at the second check (about 4 minutes after the import; indexing unfinished)

| Metric | Observed |
|---|---|
| job pages with chunks | 121 |
| chunks / embeddings | 1632 / 1030 (embedding still in progress) |
| company pages skipped | 97 |
| kg_node / kg_edge / kg_evidence | 361 / 466 / 628 |
| job-page proposals: rejected / accepted | 132 / 546, **rate 19.5 %** (limit 10 %) |
| new dead letters since the run start | 0 |
| cost since the run start / total in `ai_usage` | $0.0783 / $0.1004 |
| jobs left in `ai.jobs` | 375 (worker stopped) |

**Gate failed on the rejection rate only.** No dead letters, edges > 0, cost far below $2. Worker stopped as agreed; no retry was made and no further model calls happened.

## Rejections on job pages (observed, read-only)

| Site | Reason | Count |
|---|---|---|
| arbeitnow | span_not_in_chunk | 86 |
| weworkremotely | span_not_in_chunk | 23 |
| arbeitnow | endpoint_types_not_allowed (e.g. `Job -LOCATED_IN-> Company`) | 15 |
| arbeitnow | unknown_node_ref | 5 |
| weworkremotely | unknown_node_ref | 2 |
| arbeitnow | invalid_json | 1 |

Check of the cached model replies of the last 40 minutes against the stored chunk texts (job pages, same whitespace/case normalisation as the validator): 759 spans, **99 not found in any chunk text**. Of those, 20 appear in a chunk's heading path or in the page title (HAS_SENIORITY 13, IN_CATEGORY 5, LOCATED_IN 2), i.e. the model still quotes the title although `extract.v3` says not to. The other 79 are not found anywhere: examples are `mid/senior`, `have built with rag`, `such as c#`, `using typescript`, i.e. paraphrases or fragments from a different spelling. This check mixes replies from the last 40 minutes (including `extract.v2` ones for the pilot pages), so it is an approximation, not the validator's own count.

## Suspicious / to know

- The "rate" is per edge proposal on job pages; arbeitnow pages (33 of the 41 job pages with log rows at that moment) account for 107 of the 132 rejections.
- 17 job pages had not been extracted yet when the worker was stopped; the rate may move as the rest finish.
- `LINKS_TO` bonus not measured (no `page_links`).
- Total cost so far: **$0.1004** in `ai_usage` (embeddings partly cached; chat calls priced by prefix since the pricing fix).

## State left

Worker **stopped**, 375 jobs waiting in `ai.jobs`. Not run: `eval-resolve-chunks.mjs`, `eval.mjs --mode rag --sample 10`, `eval.mjs --mode graph`, `cost-report.mjs`, `dump-db.sh`. `db/dump.sql` in the working tree is stale (taken before indexing) and is not committed. `eval/results.json` and `report/cost.md` were not regenerated.

---

# Run 5: indexing finished and the evals (smoke test, not final)

**Smoke test, not final.** The gold answers are not human-checked. Data: Phase 1 sample export; `page_links` empty, so the `LINKS_TO` bonus was not measured. The rejection-rate gate was informational in this run; the other stop conditions (new dead letter, cost above total + $1.00, zero new edges) never fired.

## Commands

| # | Command | Observation |
|---|---|---|
| 1 | `docker compose start worker` (baseline: cost $0.10039, 466 edges, 0 dead letters) | queue grew to 956 jobs (chunk, embed and extract jobs of the imported pages), then drained |
| 2 | polling every minute | ai.jobs 0 after about 15 minutes; dead letters 0 throughout; cost $0.2607 at the end of indexing |
| 3 | `node --env-file=.env scripts/eval-resolve-chunks.mjs` | `Resolved chunk ids for 30 questions.` (0.4 s); `eval/questions.json` updated with chunk ids |
| 4 | `node --env-file=.env scripts/eval.mjs --mode rag --sample 10` | 143 s, results below; `eval/handcheck.rag.md` written |
| 5 | `node --env-file=.env scripts/eval.mjs --mode graph` | 78 s, results below |
| 6 | `node --env-file=.env scripts/cost-report.mjs` | `report/cost.md` written |
| 7 | `bash scripts/dump-db.sh` | 127,685,111 bytes of plain SQL: above GitHub's 100 MB limit, so the script now writes `db/dump.sql.gz` (37,402,503 bytes). The plain file was deleted and `db/dump.sql` is git-ignored |

## Indexing result

- Job pages chunked: arbeitnow 119, weworkremotely 11. Company pages chunked: weworkremotely 99, arbeitnow 0. 11 listing pages are skipped by the indexing policy (no chunks, no log row).
- `kg_extraction_log`: stored 1034, rejected 422, skipped 99 (all company pages, with reason and URL).
- Dead letters: 0. Usage rows with an error: 13 (12 "The model request timed out.", 1 "Network error calling the model"); all were retried inside the limit.
- `ai_usage` total: **$0.2897**.

## Rejection rate (rejected model edge proposals / (rejected + accepted), job pages)

| Scope | Accepted | Rejected | Rate |
|---|---:|---:|---:|
| Overall | 1592 | 422 | **20.9 %** |
| arbeitnow | 1396 | 386 | 21.7 % |
| weworkremotely | 196 | 36 | 15.5 % |

"Accepted" counts evidence rows (one per accepted proposal); the same edge can have more than one.

### Per edge type

| Edge type | Accepted | Rejected |
|---|---:|---:|
| REQUIRES_SKILL | 959 | 222 |
| LOCATED_IN | 311 | 78 |
| POSTED_BY | 163 | 17 |
| HAS_SENIORITY | 88 | 68 |
| IN_CATEGORY | 70 | 30 |
| PART_OF | 1 | 0 |
| (no edge type in the message, invalid JSON) | 0 | 7 |

HAS_SENIORITY: 43.6 % of its proposals rejected; REQUIRES_SKILL: 18.8 %.

### Rejection reasons (all)

| Reason | Count |
|---|---:|
| span_not_in_chunk | 345 |
| endpoint_types_not_allowed | 41 |
| unknown_node_ref | 29 |
| invalid_json | 7 |

## Nodes and edges per type (stored)

| Nodes | | Edges | |
|---|---:|---|---:|
| Skill | 559 | REQUIRES_SKILL | 874 |
| Job | 130 | LOCATED_IN | 243 |
| Company | 74 | POSTED_BY | 160 |
| Location | 56 | HAS_SENIORITY | 70 |
| Category | 45 | IN_CATEGORY | 58 |
| Seniority | 9 | PART_OF | 1 |

## 5 random accepted edges (type, job, target, quote)

1. REQUIRES_SKILL: Senior Sales Engineer - UK -> Consultative Selling: "deep understanding of sales cycles, value-based selling, and stakeholder engagement"
2. REQUIRES_SKILL: Senior Customer Support Agent (m/w/d) -> CRM-Software: "Erfahrung im Umgang mit CRM-Software und Ticketing-Systemen"
3. REQUIRES_SKILL: Investment Analyst (m/f/d) -> Equity Bridge: "Bewertungskonzepte wie Equity Bridge"
4. REQUIRES_SKILL: Fraud Prevention Engineer -> DynamoDB: "DynamoDB"
5. REQUIRES_SKILL: Product Designer UX/UI (m/w/d), Teil- oder Vollzeit, Remote -> TailwindCSS: "Frontend-Programmierkenntnisse (TailwindCSS mit DaisyUI"

(random sample of one draw; four of five are REQUIRES_SKILL, which is also 61 % of accepted proposals)

## 5 random rejected proposals

`kg_extraction_log` stores the reason and the edge as `type source -> target ref` but **not the quoted span**, so the quote of a rejected proposal cannot be shown.

1. span_not_in_chunk: PAGE -REQUIRES_SKILL-> n6
2. span_not_in_chunk: PAGE -HAS_SENIORITY-> n2
3. unknown_node_ref: PAGE -LOCATED_IN-> n1
4. span_not_in_chunk: PAGE -IN_CATEGORY-> n3
5. span_not_in_chunk: PAGE -IN_CATEGORY-> n2

## Entity resolution

Merge log: **10 decisions in total** (so the 20 requested do not exist): rule `alias` 8, rule `llm` 2. 906 aliases stored. All 10 (merged name -> canonical node):

| Rule | Merged name | Canonical | Type |
|---|---|---|---|
| alias | GCP | Google Cloud | Skill |
| alias | US | United States | Location |
| alias | München | Munich | Location |
| alias | United States of America | United States | Location |
| alias | USA | United States | Location |
| alias | Anywhere in the World | Remote | Location |
| alias | U.S. | United States | Location |
| alias | Principal | Lead | Seniority |
| llm | DACH-Raum | DACH | Location |
| llm | MS PowerPoint | PowerPoint | Skill |

## Cost per job type (`ai_usage`)

| Operation / purpose | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| Chat / Extract | 6154 | 4888 | 5,519,851 | 797,029 | 0.2513 |
| Chat / Ask | 54 | 0 | 151,474 | 4,276 | 0.0253 |
| Chat / Judge | 185 | 22 | 39,746 | 6,030 | 0.0084 |
| Embed / Index | 694 | 314 | 266,285 | 0 | 0.0047 |
| Embed / Ask | 35 | 5 | 657 | 0 | 0.0000 |
| **Total** | | | | | **0.2897** |

`report/cost.md` groups the same ledger by purpose and model (its "Ask" row is 89 calls because it merges chat and embedding rows).

## Eval results (smoke test, not final)

| Mode | n | Recall@5 | Correctness (judge) | Groundedness | Refusal on unanswerable | False refusals |
|---|---:|---:|---:|---:|---:|---:|
| rag (`--sample 10`, 10 answers for the hand check) | 30 | 86.8 % | 57.7 % | 50.0 % | 100 % | 7.7 % |
| graph | 30 | 42.9 % | 11.5 % | 46.2 % | 100 % | 50.0 % |

Per category (recall / correct): rag single-fact 100 / 80, multi-source 94.4 / 50, multi-hop 68.8 / 37.5, listing 70 / 50. graph single-fact 40 / 10, multi-source 27.8 / 0, multi-hop 43.8 / 12.5, listing 100 / 50.

## Suspicious (observed)

- **weworkremotely is almost all company pages in this sample**: 99 company pages (skipped by extraction) vs 11 job pages. arbeitnow supplies 119 of the 130 job pages. 8 of the 34 gold source URLs are weworkremotely `/company/...` pages, which have no graph edges from the model; graph mode cannot use their text.
- **Graph mode is much worse than RAG** (recall 42.9 % vs 86.8 %, 50 % false refusals vs 7.7 %). Cause not investigated in this run.
- **Odd Seniority nodes**: "Commercial", "Creative Strategist", "Founding" are stored as Seniority nodes. Not seniority levels in the ontology sense; not yet investigated.
- Only 10 merge decisions exist; 8 are the static alias table, 2 came from the model.
- Rejected proposals do not keep their quoted span in the log, so the 345 `span_not_in_chunk` rejections cannot be inspected after the fact.
- `db/dump.sql` was 127 MB (ai_cache 31 MB, chunk_embeddings 26 MB, page_versions 19 MB, kg_node 15 MB); replaced by a gzip file.
- The RAG groundedness is 50 % and multi-hop groundedness 0 %.
- `eval/questions.json` changed by about 2,000 lines (chunk ids resolved).

# Run 6: final eval on the restored database

Data: the database restored from `db/dump.sql.gz` (1704 chunks, 882 graph nodes, 1302 edges), worker stopped, one run per mode with `node --env-file=.env scripts/eval.mjs --mode rag|graph`. Gold answers: 6 `human checked`, 24 `verified against stored chunks (auto)` (see `eval/README.md`). Model answers are not deterministic, so a rerun can differ by a few questions.

| Mode | n | Recall@5 | Correctness (judge) | Groundedness | Refusal on unanswerable | False refusals |
|---|---:|---:|---:|---:|---:|---:|
| rag | 30 | 87.4 % | 53.8 % | 56.5 % | 100.0 % | 11.5 % |
| graph | 30 | 82.2 % | 50.0 % | 61.1 % | 100.0 % | 30.8 % |

Per category (recall / correct): rag single-fact 100.0 / 80.0, multi-source 94.4 / 50.0, multi-hop 70.8 / 37.5, listing 70.0 / 0.0. graph single-fact 100.0 / 60.0, multi-source 91.7 / 16.7, multi-hop 51.0 / 50.0, listing 90.0 / 100.0.

Cost of this run: about $0.03 (ledger $1.17 before, $1.20 after; `report/cost.md` regenerated).

# Run 7: fresh crawl of the real sites (plan, 2026-12-16)

Branches: tag `snapshot-final` and branch `snapshot-submit` keep the Phase 1 snapshot submission untouched; work continues on `phase2-fresh`.

Estimate before starting (from Runs 2 to 6 and `report/cost.md`): one extraction pass over about 1,700 chunks is roughly $0.45 (the extract
calls of earlier runs average $0.00026 each), embeddings about $0.005, the eval and judge calls about $0.1: **extra cost about $0.6 to $0.8**, under the
$3 gate. Time: crawl about 6 minutes (arbeitnow is limited to 0.5 requests per second), indexing about 15 minutes with 3 workers, each eval about 5 minutes.

Crawl limits chosen to match the sample (120 pages per site): arbeitnow `maxPages` 160, weworkremotely `maxPages` 140, mode Full, started with
`scripts/api-post.mjs` (new; reads the login from the environment like `scripts/api.mjs`, prints no credential). remoteok is not crawled and stays excluded from AI.

## Run 7, stage 2: crawl and indexing (2026-12-16, times UTC)

| Step | Observation |
|---|---|
| 12:02 | 3 workers started, queues empty of real-site jobs (only 21 old dead letters in `crawl.dlq`) |
| 12:03:20 | crawls started with `scripts/api-post.mjs`: arbeitnow (maxPages 160), weworkremotely (maxPages 140), Full |
| about 12:10 | both crawls Completed (about 7 minutes); the AI queue was draining |
| 12:11 | **55 AI jobs dead-lettered**: "The provider rate limit is exhausted" (3 workers x prefetch 4 hit the OpenAI limit): 53 ExtractGraph, 2 EmbedChunks |
| 12:16 | scaled to 1 worker, deleted the 55 `ai_dead_letters` rows (manual data fix: the reconciler skips dead keys), the reconciler re-queued them (44 + 19 jobs) |
| 12:20 | all done: 0 dead letters, 0 chunks without embedding, 0 page versions without an extraction log row |

Pages after the run: arbeitnow 265 (160 seen today, 145 of them new), weworkremotely 237 (140 seen today, 117 new). **202 older sample pages were not
seen in this crawl** (the crawler does not mark unseen pages removed), so the database holds the new pages **and** the old ones. Current chunks 3,668
(arbeitnow 1,892, weworkremotely 1,776), graph nodes 2,109, edges 4,161, evidence rows 5,497. `ai_usage` total $1.2035 -> $1.8757 (about $0.67 added, including about $0.03 of rehearsal questions).
