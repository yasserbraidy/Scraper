# Repository map

Generated 2026-12-16 on branch `phase2-fresh` . Read-only survey made while preparing the submission: nothing was deleted, moved or edited.
Method: `git ls-files`, `git ls-files --others`, `git status --ignored`, and a script that counts, for every tracked file outside `src/` and `tests/`, how many other tracked text files mention its path or file name (README, docs, report, scripts, CI, docker-compose, CLAUDE.md, code). Result files under `eval/results*`, `eval/prev`, `db/` and the PDFs were not searched as readers.
`.env` was not opened.

Class legend: **REQUIRED-P1 / REQUIRED-P2** = a deliverable named in the Phase 1 / Phase 2 assignment, **CODE** = needed to run, **DOC** = referenced by the report or README, **GENERATED** = a script can recreate it, **OBSOLETE** = nothing references it.
Where a file is both required and generated, the class is the required one and the generator is named in the "what it is" column.

## 1. Counts

| | Files |
|---|---:|
| **Tracked** | **339** |
| Untracked (not ignored) | 2 (`eval/run.rag.log`, `eval/run.graph.log`: logs of the last eval run) |
| Git-ignored | 10,721 (about 8,841 in `src/Scraper.Client` = `node_modules`/`build`, the rest `bin/` and `obj/` of the .NET projects, plus `.env`, `certs/`, `docker-compose.override.yml`) |

| Top-level folder | Tracked files |
|---|---:|
| `src/` | 201 (Client 63, Application 51, Infrastructure 39, Domain 23, Api 14, TestSite 5, Worker 4, Migrator 2) |
| `scripts/` | 34 |
| `tests/` | 31 |
| `eval/` | 26 |
| `docs/` | 22 |
| (repo root) | 11 |
| `prompts/` | 6 |
| `report/`, `config/` | 2 each |
| `graph/`, `db/`, `.github/`, `.claude/` | 1 each |
| **Total** | **339** |

## 2. Tables per folder

### Repository root (11 tracked, 3 ignored local files)

| path | what it is | who uses it | class |
|---|---|---|---|
| `README.md` | setup, run, scale workers, eval and restore instructions | reader, `report/report.md` | REQUIRED-P1 |
| `CLAUDE.md` | rules for working in the repo (secrets, stages, AI rules) | README, `docs/phase2-plan.md` | DOC |
| `Scraper.slnx` | .NET solution | CI, Dockerfile, README, CLAUDE.md | CODE |
| `Directory.Build.props`, `Directory.Build.targets` | shared MSBuild settings | CI, Dockerfile | CODE |
| `Dockerfile` | multi-target image build (api, worker, migrator, testsite) | `docker-compose.yml` (`build: { target: ... }`; not named by path) | CODE |
| `docker-compose.yml` | the stack: api, worker, postgres, rabbitmq, redis, testsite, migrator | README, report | CODE |
| `.env.example` | placeholder environment variables | CI, README, CLAUDE.md | CODE |
| `.gitignore`, `.dockerignore`, `.editorconfig` | tool config (no file mentions them by name; the tools read them) | git, docker build, editors/`dotnet format` | CODE |
| `.env` (ignored) | real local settings and secrets, **not opened** | compose, scripts (`scripts/load-env.mjs`) | CODE (local only) |
| `docker-compose.override.yml` (ignored) | local override, not in the repo | compose on this machine | CODE (local only) |
| `certs/` (ignored, 2 files + `nssdb/`) | local TLS trust files (git-ignored) | a local setup only | CODE (local only) |

### `.github/`, `.claude/`, `config/`, `db/`, `graph/`, `report/`

| path | what it is | who uses it | class |
|---|---|---|---|
| `.github/workflows/ci.yml` | CI: format, build, unit tests, client checks, smoke | GitHub Actions, README | REQUIRED-P1 (CI) |
| `.claude/settings.json` | Claude Code permission rules (denies reading `.env`) | the assistant tooling, README, report | DOC |
| `config/sites.json` | the three real sites (rate, depth, AI index patterns) | Dockerfile, README, scripts, API | CODE |
| `config/sites.local.json` | local test-site definitions (demo-static, demo-js, demo-catalog, chaos-lab) | compose, CI, README | CODE |
| `db/dump.sql.gz` (58 MB, `ai_cache` data excluded) | PostgreSQL dump of the indexed fresh crawl (`scripts/dump-db.sh`) | `scripts/restore-db.sh`, README | REQUIRED-P2 |
| `graph/ontology.md` | ontology document | README, report, `Ontology.cs` | REQUIRED-P2 |
| `report/report.md` | the Phase 2 report | README | REQUIRED-P2 |
| `report/cost.md` | cost report from the ledger (`scripts/cost-report.mjs`) | README, report | GENERATED |

### `prompts/` (6)

| path | what it is | who uses it | class |
|---|---|---|---|
| `ask.v1.md`, `grounded.v1.md`, `judge.v1.md`, `merge.v1.md`, `extract.v5.md`, `rerank.v1.md` | versioned prompt templates (answer, groundedness, judge, entity merge, extraction, re-ranking) | `Features/Ask/Prompts.cs` and the extraction/merge code; report | REQUIRED-P2 |

### `docs/` (22)

| path | what it is | who uses it | class |
|---|---|---|---|
| `Distributed Web Scraper — Phase 2 RAG and GraphRAG.pdf` | the Phase 2 assignment brief | `docs/phase2-plan.md` | DOC |
| `Distributed Web Scraper — Phase 1 Crawling, Queuing & Distributed Workers.pdf` | the Phase 1 assignment brief | nothing | **OBSOLETE** (candidate) |
| `LLM Engineering Handbook.pdf`, `LLM_Fundamentals_Handbook.pdf`, `RAG Handbook.pdf`, `RAG_Engineering_Handbook.md.pdf`, `Session 17 - Quality Engineering Handbook.pdf`, `Session 18 - GraphRAG Handbook.pdf` (6) | course handbooks | nothing | **OBSOLETE** (candidate) |
| `phase2-plan.md` | Phase 2 plan and stages | CLAUDE.md, README, report | DOC |
| `run-log.md` | log of every run, with timings and costs | report | DOC |
| `graph-diagnosis.md` | graph eval diagnosis and ontology change | report | DOC |
| `test-site.md` | how the local test site works | README | DOC |
| `report/report.pdf`, `report/report.html` | the Phase 1 report (built by `scripts/build-report.mjs` from the repo data) | README, build script | REQUIRED-P1 |
| `report/video-outline.md` | outline of the demo video | report | DOC |
| `benchmark/results.json`, `results.md`, `throughput.svg` | Phase 1 worker-scaling benchmark (`scripts/benchmark.mjs`) | README, report, build-report | DOC |
| `sample-data/arbeitnow.ndjson`, `weworkremotely.ndjson`, `remoteok.ndjson` | Phase 1 sample export: 120 documents per site (`scripts/export-sample.mjs`) | `scripts/import-sample.mjs` (glob), README | REQUIRED-P1 |
| `sample-data/README.md` | format of the export | README, run-log, report | DOC |

### `eval/` (26 tracked + 2 untracked logs)

| path | what it is | who uses it | class |
|---|---|---|---|
| `questions.json` | the 30 evaluation questions with gold answers and evidence | eval scripts, README, report | REQUIRED-P2 |
| `results.json`, `results.rag.json`, `results.graph.json` | results of the final eval, both modes | README, report | REQUIRED-P2 |
| `README.md` | metric definitions and gold-status rules | README, report | DOC |
| `changed-questions.md` | list of questions changed for the fresh crawl, for hand checking | README, report | DOC |
| `merge-check.md` | 20 merges to hand-check (`scripts/merge-check.mjs`) | report | GENERATED |
| `handcheck.rag.md` | 10 hand-graded RAG answers (judge check) | run-log, report | DOC |
| `revalidate.json` | output of `scripts/eval-revalidate.mjs` | nothing but that script | GENERATED |
| `questions.snapshot.json`, `results.graph.snapshot.json`, `results.rag.snapshot.json`, `results.snapshot.json` | the Phase 1 snapshot question set and results | report (by glob `eval/results.*.snapshot.json` and `eval/questions.snapshot.json`), `eval-regenerate.mjs` | DOC |
| `prev/results.rag.json`, `prev/results.graph.json`, `prev/results.rag.v2.json`, `prev/results.graph.v2.json` | results before the q02/q07/q08 fix and before the cross-site replacement | report (by name and glob) | DOC |
| `results.graph.before.json`, `results.graph.before-ontology.json`, `results.rag.before-ontology.json` (3) | earlier graph/RAG runs for the ontology comparison | `docs/graph-diagnosis.md` | DOC |
| `graph-diagnosis.before.json`, `.after.json`, `.after-ontology.json` (3) | diagnosis output (`scripts/graph-diagnose.mjs`) | `docs/graph-diagnosis.md` | DOC |
| `extraction-stats.before.txt`, `.after.txt`, `.after-v4.txt` (3) | extraction statistics (`scripts/extraction-stats.sql`) | `docs/graph-diagnosis.md` | DOC |
| `run.rag.log`, `run.graph.log` (untracked) | console output of the last eval run | nothing | GENERATED |

### `scripts/` (34)

| path | what it is | who uses it | class |
|---|---|---|---|
| `api.mjs`, `api-post.mjs`, `load-env.mjs` | authenticated GET/POST helpers and a quiet `.env` loader (print no secrets) | run-log, eval scripts | CODE |
| `eval.mjs`, `eval-metrics.mjs`, `eval-resolve-chunks.mjs`, `eval-regenerate.mjs`, `merge-check.mjs` | run the eval, metrics, resolve chunk ids, rebuild questions, merge hand-check | README, eval README, report | CODE |
| `eval-revalidate.mjs` | re-check each question against current chunks | only `eval/revalidate.json` (its own output) and my notes | **OBSOLETE** (candidate; not documented anywhere) |
| `cost-report.mjs`, `cost-format.mjs` | cost report | README, run-log | CODE |
| `dump-db.sh`, `restore-db.sh` | database dump and restore | README, run-log | CODE |
| `reindex.mjs`, `graph-diagnose.mjs`, `export-merges.mjs`, `pipeline-gate.sh`, `pipeline-gate.sql` | indexing and diagnosis helpers | run-log, graph-diagnosis, README | CODE |
| `extraction-stats.sql` | SQL behind `eval/extraction-stats.*.txt` | `docs/graph-diagnosis.md` (by name `extraction-stats`, not path) | DOC |
| `crawl.mjs`, `inspect-doc.mjs`, `demo-versioning.mjs`, `smoke.mjs`, `benchmark.mjs`, `autoscale.mjs` | Phase 1 helpers (crawl, inspect, versioning demo, CI smoke, benchmark, autoscaler) | README, CI | CODE |
| `export-sample.mjs`, `import-sample.mjs`, `import-sample-lib.mjs` | sample export/import | README, sample-data README | CODE |
| `build-report.mjs` | builds `docs/report/report.html/pdf` | `docs/phase2-plan.md` | CODE |
| `check-tracking.mjs` | calls the tracking endpoints against a running stack | nothing | **OBSOLETE** (candidate) |
| `autoscale.test.mjs`, `cost.test.mjs`, `eval.test.mjs`, `import-sample.test.mjs` (4) | node tests | `node --test scripts/*.test.mjs` (glob) | CODE |

### `src/` (201)

| path | what it is | who uses it | class |
|---|---|---|---|
| `Scraper.Domain/` (23: Common 3, Crawling 3, Documents 5, Entities 7, Enums 1, Graph 3, 1 file) | entities, chunker, PCA, ontology, no dependencies | Application and up | CODE |
| `Scraper.Application/` (51: Features 28, Abstractions 10, Common 8, Crawling 2, Sites 1, 2 files) | CQRS handlers, ports | Infrastructure, Api, Worker | CODE |
| `Scraper.Infrastructure/` (39: Persistence 22 incl. migrations, Messaging 5, Crawling 5, Ai, Health, Redis, Security 1 each, 3 files) | EF Core, RabbitMQ, Redis, HTTP, OpenAI client | Api, Worker, Migrator | CODE |
| `Scraper.Api/` (14: Controllers 7, Common 2, Infrastructure 1, Properties 1, 3 files) | REST API, also serves the built client | compose, CI | CODE |
| `Scraper.Worker/` (4), `Scraper.Migrator/` (2), `Scraper.TestSite/` (5) | queue consumer, migration runner, local test site | compose | CODE |
| `Scraper.Client/` (63: `src/` 55: components 26, pages 9, domain 8, application 4, api 3, 5 others; 8 config/package files) | React + Vite + TypeScript client | Dockerfile, CI | CODE |

### `tests/` (31)

| path | what it is | who uses it | class |
|---|---|---|---|
| `Scraper.UnitTests/*.cs` + csproj (16) | xUnit tests | CI, CLAUDE.md | CODE |
| `Scraper.UnitTests/Fixtures/` (15 saved HTML/JSON files) | fixtures for the tests (no network) | the tests | CODE |

## 3. How OBSOLETE and GENERATED were checked

- **Search used:** a script that, for each tracked file outside `src/` and `tests/`, looks for its full path or its file name in every other tracked text file (README, docs, report, scripts, CI workflow, docker-compose, CLAUDE.md, source); then `git grep -F` of the stem for each zero-hit file.
- **OBSOLETE candidates (nothing found):**
  - 6 handbook PDFs and the Phase 1 brief PDF: no hit for "Handbook", "Session 18", "GraphRAG Handbook" or the file names in README, report, docs, scripts, CI, compose or code.
  - `scripts/check-tracking.mjs`: the stem occurs only inside the file itself.
  - `scripts/eval-revalidate.mjs`: the stem occurs only inside the file itself; its output `eval/revalidate.json` names it. Not in `eval/README.md`.
- **Not obsolete although the path search found 0 hits:** `Dockerfile` (compose `build: { target: ... }`), `.gitignore`/`.dockerignore`/`.editorconfig` (read by tools), `scripts/autoscale.test.mjs` (node test glob), `prompts/rerank.v1.md` (`Prompts.cs` constant `RerankVersion = "rerank.v1"`), `scripts/extraction-stats.sql` (named by stem in `docs/graph-diagnosis.md`), the snapshot/`v2` eval files (mentioned by glob in `report/report.md`), the three NDJSON sample files (loaded by glob).
- **GENERATED:** `report/cost.md` (`cost-report.mjs`), `eval/merge-check.md` (`merge-check.mjs`), `eval/revalidate.json` (`eval-revalidate.mjs`), `eval/run.*.log` (console logs), and, while required, `db/dump.sql.gz` (`dump-db.sh`), `docs/report/report.html|pdf` (`build-report.mjs`), `docs/sample-data/*.ndjson` (`export-sample.mjs`), `docs/benchmark/*` (`benchmark.mjs`). Each is named by its generator in README, scripts or docs.

## 4. Deliverables checklist

### Phase 1

| Deliverable | Path / evidence | Status |
|---|---|---|
| Repo link | git remote `origin` = the GitHub repository `Scraper` | see the submission commits |
| CI passing | `.github/workflows/ci.yml` (format, build, tests, client, smoke) | file present; **pass status not verifiable locally** (`dotnet format --verify-no-changes` is known to fail locally on CRLF) |
| README with setup and how to scale workers | `README.md` ("Scale workers" section, `docker compose up -d --scale worker=4`) | present |
| Sample export, at least 100 cleaned documents per site, one with several versions | `docs/sample-data/*.ndjson`: 120 documents each; 10 documents per site have more than one version (max 3 / 5 / 3 versions) | present |
| Report as PDF | `docs/report/report.pdf` (Phase 1 report) | present (not checked that it is current) |
| Video link | none; only `docs/report/video-outline.md` | **missing** |

### Phase 2

| Deliverable | Path / evidence | Status |
|---|---|---|
| Updated repository | branch `phase2-fresh` (fresh crawl) and `snapshot-submit` (earlier snapshot); pushed with the submission | see the push log |
| `eval/questions.json` with results | `eval/questions.json`, `eval/results.json`, `eval/results.rag.json`, `eval/results.graph.json` | present |
| Ontology document | `graph/ontology.md` | present |
| Prompt templates in the repository | `prompts/` (6 files) | present |
| Database dump | `db/dump.sql.gz` (57.8 MB after excluding the `ai_cache` data; was 97.9 MB) | present, under the 100 MB limit (GitHub warns above 50 MB) |
| The report | `report/report.md` (no PDF of it exists) | present as Markdown; **PDF missing** if the Phase 2 report must be a PDF |
| Video link | `report/report.md` section 9: "Link: not recorded yet" | **missing** |

## 5. Secrets and machine-specific items

- **No secret found in tracked files.** `git grep` for OpenAI-style keys, private-key headers, GitHub tokens and quoted `password`/`api_key` assignments returned nothing. `.env.example` holds placeholders only. `.env` is git-ignored and was not opened.
- **Ignored, not in the repository:** `.env`, `certs/`, `docker-compose.override.yml` (excluded by `.gitignore` or `.git/info/exclude`).
- **Local paths in tracked files:** only the browser locations that `scripts/build-report.mjs` tries when it prints the PDF; no user or company names.
- **Other:** `.claude/settings.json` is tool configuration (deny rules), not a secret. `db/dump.sql.gz` is dumped without `users` and `refresh_tokens` rows (`scripts/dump-db.sh`) but contains the crawled page text and the cost ledger.
