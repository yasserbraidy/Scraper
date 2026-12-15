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
