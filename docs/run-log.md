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
