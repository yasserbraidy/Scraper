# Distributed Web Scraper (Phase 1)

A distributed, fault-tolerant crawler that extracts, cleans, versions and serves book-catalog data from three sites,
through an authenticated API and a web UI. Theme: **books and literature catalogs**.

| Part | Technology |
|---|---|
| API, workers, migrator | .NET 11, Clean Architecture, CQRS + Result pattern (MediatR), Repository pattern, EF Core |
| Database | PostgreSQL 17 (full-text search with `tsvector` + GIN) |
| Queue | RabbitMQ (acks, retry/delay queues, dead-letter queue) |
| Cache / coordination | Redis (shared seen set, per-domain token bucket, robots cache, worker heartbeats) |
| Fetching | `HttpClient` for static pages, Playwright (headless Chromium) for JavaScript pages, chosen per site |
| Parsing | AngleSharp (HTML5 parser + CSS selectors; no regex, no AI) |
| UI | React + TypeScript (Vite), in `src/Scraper.Client`, served by the API from the same origin |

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
config/sites.json           the three sites: fetch mode, rate limit, limits, selectors, fields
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

## Scale workers

```bash
docker compose up -d --scale worker=4
```

Workers share only RabbitMQ, PostgreSQL and Redis. The per-domain rate limit lives in Redis, so the site receives at most
its configured requests per second in total, however many workers run.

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
- **Jobs** (`GET /api/v1/jobs`): every URL job with status, attempts, HTTP code and error, filterable by crawl, site and status.
- **Activity** (`GET /api/v1/activity`): timeline of crawls, retries, dead letters and page changes.
- **Changes** (`GET /api/v1/changes`, `GET /api/v1/documents/{id}/diff`): new, changed and removed documents with a block-level diff between versions.

## Develop and test

```bash
dotnet build Scraper.slnx
dotnet test tests/Scraper.UnitTests        # no network, no Docker: saved HTML fixtures only
cd src/Scraper.Client && npm ci && npm run lint && npm test && npm run build
```

Unit tests cover URL normalization, robots.txt, change detection (content hashing), HTML cleaning, schema validation
and backoff.

## Compliance

Every URL is checked against the site's `robots.txt` before it is fetched, requests carry a descriptive User-Agent with a
contact address (`Crawler__UserAgent`), and nothing behind logins, paywalls or CAPTCHAs is crawled. The three bundled sites are
served by the local test site, which we own and which publishes a real `robots.txt`. To crawl a real site, add it to
`config/sites.json` after reading its terms of service and `robots.txt`.
