# Distributed Web Scraper (Phase 1)

A distributed, fault-tolerant crawler that extracts, cleans, versions and serves job-board data from three real sites,
through an authenticated API and a web UI. Extraction is **selectors only** (no AI): every site is described in
`config/sites.json`.

| Site | Kind | Fetch | What is crawled |
|---|---|---|---|
| [We Work Remotely](https://weworkremotely.com) (`weworkremotely`) | static, server-rendered | `HttpClient` | job list, categories, company pages, job pages |
| [Arbeitnow](https://www.arbeitnow.com) (`arbeitnow`) | paginated listing + detail pages | `HttpClient` | up to 50 listing pages (`?page=N`) and their job pages, capped at 700 pages per crawl |
| [Remote OK](https://remoteok.com) (`remoteok`) | JavaScript-rendered job list | Playwright (headless Chromium) | developer job list and job pages |

The app lists only these three job sites. A local test site (`demo-*`, `chaos-lab`, in `config/sites.local.json`; fake remote job postings) with the same
three site types and a failure-injection lab is bundled for the benchmark, versioning demo and failure scenarios; it is off by
default. Turn it on with `SITES_EXTRA=config/sites.local.json` (PowerShell: `$env:SITES_EXTRA="config/sites.local.json"; docker compose up -d`),
see [docs/test-site.md](docs/test-site.md).

Relative times such as "2 hours ago" are never stored: `<time datetime>` elements are replaced by their absolute date and the sites' relative-time
labels are removed, so a page is versioned only when its real content changes.

## At a glance

- **Crawler:** three real job boards (static, paginated, JavaScript-rendered), RabbitMQ jobs with retry and dead-letter queues, Redis-shared politeness state.
- **Scaling (local test site, 737 pages):** 305 pages/min with 1 worker, 1,295 pages/min with 8 workers (4.26x; see [Benchmark](#benchmark)).
- **RAG and GraphRAG:** cited answers over a fresh crawl indexed on 2026-12-16: 3,668 chunks, 2,109 graph nodes, 4,161 edges. Evaluated on 30 questions; the gold answers are auto-verified, not human-checked. Results, costs ($1.92 total model spend) and limits: [report/report.md](report/report.md).
- **Quality gates:** CI runs format, build, .NET unit tests, client lint and tests, and a Docker end-to-end smoke test.

| Part | Technology |
|---|---|
| API, workers, migrator | .NET 11, Clean Architecture, CQRS + Result pattern (MediatR), Repository pattern, EF Core |
| Database | PostgreSQL 17 (full-text search with `tsvector` + GIN) |
| Queue | RabbitMQ (acks, retry/delay queues, dead-letter queue) |
| Cache / coordination | Redis (shared seen set, per-domain token bucket, robots cache, worker heartbeats) |
| Fetching | `HttpClient` for static pages, Playwright (headless Chromium) for JavaScript pages, chosen per site |
| Parsing | AngleSharp (HTML5 parser + CSS selectors; no regex, no AI) |
| UI | React + TypeScript (Vite), in `src/Scraper.Client`, served by the API from the same origin |

Report with the architecture diagram, the life of a URL, crash recovery, the data model, technology choices, benchmark
and compliance: [docs/report/report.pdf](docs/report/report.pdf) (HTML: `docs/report/report.html`).

## Phase 2: RAG and GraphRAG (Track 1: GraphRAG)

The Phase 2 report (results, cost, ontology, failure analyses, limitations) is [report/report.md](report/report.md).

Phase 2 adds cited question answering on top of the crawled data: structure-aware chunking, embeddings in pgvector, hybrid
(keyword + vector) retrieval, and a knowledge graph in PostgreSQL for multi-hop questions. **Declared track: Track 1, GraphRAG.**
Plan and stages: [docs/phase2-plan.md](docs/phase2-plan.md). Rules for working on it: [CLAUDE.md](CLAUDE.md).

All model work (chunking, embedding, extraction) runs as queued jobs on the workers (`ai.jobs` queue, same retries, backoff and
dead-letter handling as crawl jobs). Every call goes through `ILlmClient` / `IEmbeddingClient` (OpenAI implementation), is cached by
content hash and recorded with its cost (`ai_usage`). Model names, dimensions and prices are in the `Ai` section of
`appsettings.json`. The API key is read **only from the `OPENAI_API_KEY` environment variable**; export it in your shell before
`docker compose up` and never put it in `.env` or any file in the repository. `Ai:ExcludedSites` (default `remoteok`, whose robots
content signals reserve AI use) lists sites whose content is never sent to a model.

### Phase 2 endpoints (all under `/api/v1`, Viewer unless noted)

| Endpoint | Purpose |
|---|---|
| `GET /search/hybrid?q=&site=&limit=` | keyword + vector search fused with RRF; both scores per hit |
| `POST /ask` `{question, mode: "rag"\|"graph", site?, depth?}` | cited answer, refusal when the sources lack it; graph mode also returns the subgraph |
| `GET /graph/search?q=&type=` | find graph nodes by name |
| `GET /graph/nodes/{id}/neighbors?depth=` | subgraph within N hops with the evidence (URL + span) of every edge |
| `GET /graph/stats`, `GET /graph/merges?take=` (Admin) | graph size; random sample of entity merges for the hand check |
| `POST /ai/reindex?site=` (Admin) | queue chunking (then embedding and extraction) of every current page version; enqueue only |
| `GET /chunks?url=` | current chunks (ids, heading paths) of a page: the evidence ids for gold answers |
| `POST /eval/grounded` (Admin) | groundedness judge used by `scripts/eval.mjs` |
| `GET /ai/usage?days=` | model cost by purpose, model and day; cache hit ratio |
| `POST /eval/judge` (Admin) | LLM judge used by `scripts/eval.mjs` |

UI: **Ask** (RAG / GraphRAG toggle, numbered citations), **Graph** (neighbourhood explorer, click an edge for its evidence) and
**AI cost**. Evaluation: [eval/README.md](eval/README.md). Ontology: [graph/ontology.md](graph/ontology.md). Prompts: `prompts/`.
Optional: `Ai:AskMaxDistance` (refuse when the closest chunk is too far), `Ai:RerankTop` (model re-ranking of the top N chunks, 0 = off),
`Ai:GraphLinkEdges` (LINKS_TO edges from the link table), `Ai:GraphLinkMaxDistance` (link questions to nodes by embedding).
`scripts/eval-resolve-chunks.mjs` adds chunk ids to the gold evidence once the pages are indexed. `scripts/dump-db.sh` writes `db/dump.sql.gz` (no user or token rows); `node scripts/cost-report.mjs` writes `report/cost.md` from the ledger; the report skeleton is `report/report.md`; `node scripts/export-merges.mjs` exports 20 entity merges for the hand check.

## Layout

```
src/Scraper.Domain          entities, URL normalizer, robots.txt parser, backoff policy, content hashing (no dependencies)
src/Scraper.Application     CQRS commands/queries, ports (interfaces), crawl frontier, schema validation
src/Scraper.Infrastructure  EF Core, RabbitMQ, Redis, fetchers, HTML parser, JWT
src/Scraper.Api             REST API + Swagger (/swagger) + serves the React client
src/Scraper.Worker          stateless queue consumer (scale this container)
src/Scraper.Migrator        one-shot: applies EF migrations, seeds the admin and viewer accounts
src/Scraper.TestSite        local site with the three site types and a failure-injection lab
src/Scraper.Client          React + TypeScript UI (domain / application / infrastructure / presentation)
config/sites.json           the sites: fetch mode, rate limit, limits, selectors, fields
scripts/                    smoke test, crawl/inspect helpers, benchmark, autoscaler, sample export, versioning demo, report builder
docs/                       test-site notes, benchmark results, sample data, report
tests/Scraper.UnitTests     unit tests on saved HTML fixtures
```

## Run (one command)

```bash
cp .env.example .env        # then replace every CHANGE_ME (.env is git-ignored)
docker compose up --build
```

- UI and API: http://localhost:8080 (Swagger at `/swagger`, health at `/health`)
- Local test site: http://localhost:8081 (site A `/a/`, site B `/b/`, site C `/c/`, failure lab `/chaos/`)
- RabbitMQ management: http://localhost:15672
- Sign in with `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD` (admin) or `SEED_VIEWER_EMAIL` / `SEED_VIEWER_PASSWORD` (viewer).

Set `CRAWLER_USER_AGENT` in `.env` to a descriptive User-Agent with a contact address, for example
`ScraperBot/1.0 (+https://github.com/yasserbraidy/Scraper/issues)`.

## Run on a new machine

Restores the indexed data (crawled pages, chunks, embeddings, knowledge graph, cost ledger) from `db/dump.sql.gz` so the final eval runs without crawling or paying for indexing again. The dump (about 58 MB) holds every table except the **data of `ai_cache`** (the model-response cache, 77 MB), which is restored **empty**: nothing needs it to work, and the only effect is that each question you ask and each judge call in the eval is paid for once instead of coming from the cache (about $0.05 per eval mode, as in step 5). Indexing is not repeated, because chunks, embeddings and the graph are in the dump. Needs Docker with Compose, Node 20 or newer, and the repository checked out.

1. **Create `.env` in the repository root** (next to `docker-compose.yml`; it is git-ignored, never commit it): `cp .env.example .env`, then replace every `CHANGE_ME`. Variable names:
   `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`, `RABBITMQ_USER`, `RABBITMQ_PASSWORD`, `JWT_KEY`, `SEED_ADMIN_EMAIL`, `SEED_ADMIN_PASSWORD`, `SEED_VIEWER_EMAIL`, `SEED_VIEWER_PASSWORD`,
   and optional `API_PORT`, `TESTSITE_PORT`, `RABBITMQ_UI_PORT`, `TESTSITE_LATENCY_MS`, `TESTSITE_URL`, `CRAWLER_USER_AGENT`, `CRAWLER_MAX_ATTEMPTS`.
   The model key is **not** in `.env`: export `OPENAI_API_KEY` in the shell that runs `docker compose` (the eval asks and judges through the api container, which reads it from the environment).
   The eval scripts read `SEED_ADMIN_EMAIL` and `SEED_ADMIN_PASSWORD` (or `EVAL_EMAIL` / `EVAL_PASSWORD` if you prefer a separate account), and optionally `API_URL`.
2. **Start the stack:** `docker compose up -d --build`. The migrator creates the empty schema and the two seed accounts.
3. **Restore the data:** `bash scripts/restore-db.sh`. It stops api and worker, recreates the database named by `POSTGRES_DB`, loads `db/dump.sql.gz`, prints row counts (`page_chunks` 3873, `chunk_embeddings` 3873, `kg_node` 2109, `kg_edge` 4161, `kg_evidence` 5497, `ai_cache` 0, ...), runs the migrator once more to re-create the seed accounts (the dump contains no users or tokens), and starts api and worker again.
   The database user and name are read inside the postgres container; the script never prints a credential. To try a restore without touching the stack: `bash scripts/restore-db.sh --database restore_test --drop-after`.
4. **Check:** `curl http://localhost:8080/health` returns 200. To keep the restored data from being re-indexed or changed, you can stop the worker: `docker compose stop worker`.
5. **Run the final eval** (the credentials and `API_URL` come from `.env` through `--env-file`; `OPENAI_API_KEY` from your shell; each run calls the model for the answers and the judge, about $0.05 per mode):

```bash
node --env-file=.env scripts/eval-resolve-chunks.mjs      # chunk ids of the gold evidence (writes eval/questions.json; skip if unchanged)
node --env-file=.env scripts/eval.mjs --mode rag
node --env-file=.env scripts/eval.mjs --mode graph
node --env-file=.env scripts/cost-report.mjs              # report/cost.md
```

Results are written to `eval/results.rag.json`, `eval/results.graph.json` and `eval/results.json`. Gold answers: all 30 are `verified against stored chunks (auto)`, none is `human checked` (see `eval/README.md`, `eval/changed-questions.md`); model answers are not deterministic. The dump was taken with `bash scripts/dump-db.sh` after a fresh crawl on 2026-12-16 and restores to pages 1734, page_chunks 3873 (3668 current), chunk_embeddings 3873, kg_node 2109, kg_edge 4161, kg_evidence 5497.

### Start a crawl

From the UI (the dashboard has a start-crawl form for admins) or the API:

```bash
node scripts/crawl.mjs weworkremotely 50      # small test crawl: site key, optional maxPages, optional Full|Incremental
```

or `POST /api/v1/crawls` with `{ "site": "arbeitnow", "mode": "Full", "maxPages": 700 }`. Real-site crawls run at the rate
in `config/sites.json` (1 request per second per site, however many workers run). `scripts/inspect-doc.mjs <site> <url part>`
prints the cleaned blocks and fields of one stored document.

### Behind a TLS-inspecting corporate proxy

If HTTPS fetches fail with "unable to get local issuer certificate", your network re-signs TLS. Do not disable
verification; trust the proxy's root CA locally. Put its certificate and a bundle (`system CAs + yours`) in `certs/`, and
create a git-ignored `docker-compose.override.yml`:

```yaml
x-local: &local
  environment:
    SSL_CERT_FILE: /certs/bundle.pem                  # .NET HttpClient
    CHROMIUM_TRUSTED_SPKI: "<base64 sha256 of the proxy CA public keys, comma separated>"   # headless Chromium
  volumes: ["./certs:/certs:ro", "./config:/app/config:ro"]   # config mount: edit selectors without rebuilding
services: { worker: *local, api: *local }
```

Chromium ignores `SSL_CERT_FILE`; `CHROMIUM_TRUSTED_SPKI` passes `--ignore-certificate-errors-spki-list`, which trusts only
certificates chained to those keys (every other certificate is still verified). Compute a hash with
`openssl x509 -in ca.crt -pubkey -noout | openssl pkey -pubin -outform der | openssl dgst -sha256 -binary | base64`.
`certs/` and the override file are git-ignored and docker-ignored.

## Scale workers

```bash
docker compose up -d --scale worker=4
```

**Per-site queues.** Every site has its own queue (`crawl.site.<site>`) and every worker consumes all of them, each with
its own prefetch window. Any worker can work on any site, and when only one site has jobs all workers work on it. A slow
or strictly rate-limited site (Arbeitnow at 0.5 req/s) can only occupy its own slots, so it never delays another site's
crawl. Retries wait in shared delay queues and return to their own site's queue (a headers exchange routes them by the
job's `site` header). Adding a site to `config/sites.json` creates its queue on the next start.

Workers share only RabbitMQ, PostgreSQL and Redis. The per-domain rate limit lives in Redis, so a site receives at most
its configured requests per second in total, however many workers run.

**Autoscaling (bonus):** `node scripts/autoscale.mjs` watches the queue length from `GET /api/v1/health` and runs
`docker compose up -d --scale worker=N`: scale up at once (one worker per `JOBS_PER_WORKER` = 20 queued jobs, up to
`MAX_WORKERS` = 8), scale down one worker at a time after the backlog stayed low for `COOLDOWN_SECONDS` = 60. Killing a
worker on scale-down is safe (see failure scenarios). The policy is a pure function with unit tests
(`node --test scripts/*.test.mjs`).

## Benchmark

Start the stack with `SITES_EXTRA=config/sites.local.json` first. `node scripts/benchmark.mjs` crawls the same 736 pages of the local test site (`demo-catalog`) with 1, 2, 4 and 8
workers, with 300 ms of artificial latency per page (a slow origin), after an unmeasured warm-up crawl. It writes
`docs/benchmark/results.json`, `results.md` and `throughput.svg`.

Site `demo-catalog`, 737 pages per run, 300 ms artificial latency per page, 2 concurrent jobs per worker.

| Workers | Time (s) | Pages / min | Speedup | Efficiency |
|---:|---:|---:|---:|---:|
| 1 | 145.2 | 305 | 1x | 100% |
| 2 | 83.5 | 530 | 1.74x | 87% |
| 4 | 46.4 | 952 | 3.13x | 78% |
| 8 | 34.1 | 1295 | 4.26x | 53% |
![Throughput vs workers](docs/benchmark/throughput.svg)

**Where the speedup stops.** Throughput grows almost linearly at first (2 workers: 1.74x, 4 workers: 3.13x) and then
flattens: 8 workers give 4.26x, 53% efficiency. Fitting Amdahl's law to the four points gives a serial share of about
12% (it predicts 1.78x, 2.9x and 4.3x for 2, 4 and 8 workers, close to the measurements), so the speedup is capped
near 8x however many workers run. The serial part is the structure of a crawl and the fixed cost around each job:

- **Discovery is sequential.** The home page must be fetched before the catalog pages it links to are known, and those
  before the 700 item pages. At the start and end of the run most workers are idle.
- **Per-job fixed costs.** Each job does a database upsert, Redis calls and a queue ack on top of the 300 ms fetch; they
  are small but they do not shrink when workers are added, and they all hit the same PostgreSQL and RabbitMQ.
- **Shared rate limit (by design).** Every worker takes tokens from one per-host bucket in Redis. This site allows
  40 requests per second (2400 pages per minute); the best measured run is about 1300, so the limit was not reached here,
  but it is the hard ceiling: past it, extra workers only wait for tokens. Real sites are limited to 1 request per
  second, so against them one worker is already enough and more workers only help with slow pages or the browser.

This is a fit of the measurements, not a profile of the system.

## Sample data and versioning

`node scripts/export-sample.mjs` writes at least 100 cleaned documents per site, all versions of each, to
`docs/sample-data/<site>.ndjson` (from `GET /api/v1/export/documents?site=<key>`, admin only), plus a summary in
`docs/sample-data/README.md`. Each file starts with its multi-version documents.

`node scripts/demo-versioning.mjs` shows versioning on the local test site: full crawl, edit pages through the test site's
mutation API (`POST /admin/mutate`), incremental re-crawl (unchanged pages answer 304, edited pages get a new version),
edit again, re-crawl, then prints the changes feed and a block-level diff. In the UI: Documents, open a document,
version history and diff; or the Changes page.

## Compliance

Every URL is checked against the site's `robots.txt` before it is fetched (cached in Redis), requests carry a descriptive
User-Agent with a contact address (`Crawler__UserAgent`), and nothing behind logins, paywalls, CAPTCHAs or bot checks is
crawled. No protection is bypassed. The Phase 1 extractor uses selectors only. In Phase 2, page text of We Work Remotely and Arbeitnow is sent
to the configured model provider to create embeddings, answer questions and extract graph facts (inference and retrieval, not
training; nothing is used to train a model). Remote OK is excluded from all AI processing (`Ai:ExcludedSites`) because its
robots content signals reserve AI use.

| Site | robots.txt | Terms of use (reviewed) | Rate limit | Scope |
|---|---|---|---|---|
| We Work Remotely | allows crawling | `/terms-and-conditions`: no clause on scraping or automated access, no attribution requirement | 1 req/s | job list, categories, company and job pages; `/account`, `/manage-company`, `/admin`, token URLs excluded |
| Arbeitnow | allows crawling | `/terms`: licence for personal, non-commercial viewing; copying and mirroring are not allowed; no scraping clause. This is a non-commercial academic project and the data is not republished or mirrored. The link-back duty in the terms applies to the API | 0.5 req/s (the site answered 429 at 1 req/s) | up to 50 listing pages and their job pages (700 pages per crawl), nothing else |
| Remote OK | `Crawl-delay: 1`; `Disallow` for `?action=get_jobs`, `/l/`, `/@`, `?tags`, `/track-ad`; content signals reserve AI training | the terms page could not be retrieved when reviewed (`/terms` returned 404); the API notice asks for a followed link back and a source mention | 1 req/s | job list and job pages; query-string URLs, `/l/`, `/@` excluded |

**Remote OK attribution.** Remote OK asks every user of its data to link back to the site with a followed link. The UI
shows "Job data crawled from ... Remote OK" with a followed link to <https://remoteok.com> in the footer of every page, and
every Remote OK document keeps its original URL. Source: [Remote OK](https://remoteok.com).

If a site's owner asks, remove it from `config/sites.json` and delete its documents. Re-check each site's terms before a
new full crawl; terms and robots.txt change.

## Failure scenarios (see `docs/test-site.md`, section "chaos-lab")

| Scenario | How to reproduce | Expected |
|---|---|---|
| Worker killed mid-task | `docker kill <worker container>` during a crawl | RabbitMQ redelivers the unacked job to another worker; upserts are idempotent |
| Network timeout | crawl a `/chaos/` URL that delays beyond the request timeout | retry with exponential backoff + jitter, then success or dead letter |
| Throttling (429) | `/chaos/` endpoint returning 429 with `Retry-After` | job re-scheduled no earlier than `Retry-After` |
| Always-failing URL | `/chaos/` endpoint returning 500 | after `Crawler__MaxAttempts` attempts it lands in the DLQ with its error; admin can retry it from the UI or `POST /api/v1/dlq/{id}/retry` |

## Tracking and monitoring

Beyond the required dashboard, the UI tracks the system live (read-only endpoints for viewers, all derived from the database):

- **Dashboard charts:** throughput per minute (`GET /api/v1/metrics/throughput`) and queue length / workers over time.
- **Crawl page** (`/crawls/:id`, from the Dashboard; API `GET /api/v1/jobs`): every URL job of a crawl with status, attempts, HTTP code and error, filterable by status and URL.
- **Activity** (`GET /api/v1/activity`): timeline of crawls, retries, dead letters and page changes.
- **Changes** (`GET /api/v1/changes`, `GET /api/v1/documents/{id}/diff`): new, changed and removed documents with a block-level diff between versions.

## Develop and test

```bash
dotnet build Scraper.slnx
dotnet test tests/Scraper.UnitTests        # no network, no Docker: saved HTML fixtures only
node --test scripts/*.test.mjs             # autoscaler policy
cd src/Scraper.Client && npm ci && npm run lint && npm test && npm run build
dotnet format Scraper.slnx --verify-no-changes --severity error     # lint, as in CI
```

Unit tests cover URL normalization, robots.txt, change detection (content hashing), HTML cleaning, schema validation and
backoff, and, on saved HTML of the three real sites with the real `config/sites.json`, cleaning, field extraction, link
discovery and crawl scope (`RealSiteTests`). To refresh a fixture, save the page (for Remote OK the rendered DOM from
`GET /api/v1/pages/{id}/raw`), strip scripts and styles, and keep it small.

### CI (GitHub Actions)

`.github/workflows/ci.yml` runs on every push to `main` and every pull request: backend (restore, format check, build,
tests), client (lint, tests, build, script tests) and an end-to-end job that builds the four images, starts the compose
stack and smoke-tests the local test site (never the real sites). Caches: NuGet packages (keyed on the csproj/props
files), the npm download cache (keyed on `package-lock.json`) and Docker layers through the GitHub Actions cache, one scope
per image. Superseded runs are cancelled.

## Known limitations

- **Politeness over speed.** Arbeitnow answered 429 at 1 req/s, so it is set to 0.5 req/s. A few We Work Remotely job pages
  answer 403; they are recorded as rejected and not retried, and no protection is bypassed.
- **Remote OK terms** could not be retrieved when reviewed (see Compliance); re-check before a large crawl.
- **Listing pages change constantly**, so incremental crawls of them always produce new versions.
- **Chromium and corporate proxies** need `CHROMIUM_TRUSTED_SPKI` (see above); the compose override that does it is local-only.
- The benchmark runs against the local test site; real sites are limited to about 1 request per second, which one worker
  already saturates.
