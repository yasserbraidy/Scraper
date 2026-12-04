# Test site (`Scraper.TestSite`)

A self-contained, deterministic web server themed "remote job postings" (all fictional). It is compliant by construction
(we own it, it publishes a real `robots.txt`) and lets the crawler be demoed and benchmarked offline.
It listens on `ASPNETCORE_URLS` (default `http://0.0.0.0:8080`); in Docker Compose the service name is `testsite`.

| Env var | Default | Effect |
|---|---|---|
| `ASPNETCORE_URLS` | `http://0.0.0.0:8080` | Listen address |
| `TESTSITE_LATENCY_MS` | `0` | Artificial delay on every `/c/*` request (benchmark knob) |

## Sites

| Site | Prefix | Kind | Pages |
|---|---|---|---|
| A, `demo-static` | `/a/` | server-rendered HTML, ETag / Last-Modified + 304 | 1 home + 8 categories + ~60 company pages + 150 jobs (~210) |
| B, `demo-js` | `/b/` | JavaScript-rendered (empty shell + `/b/app.js` + JSON API) | 10 list pages + 150 jobs (160) |
| C, `demo-catalog` | `/c/` | paginated job board, ETag / Last-Modified + 304 | 1 home + 35 catalog pages (20 per page) + 700 jobs (736) |
| D, `chaos-lab` | `/chaos/` | failure injection | a handful |

Routes:

- A: `/a/`, `/a/category/{category-slug}`, `/a/company/{company-slug}`, `/a/job/{slug}`.
- B: `/b/` and `/b/jobs?page=N` (list), `/b/job/{slug}` (detail). All three return the same near-empty shell
  (`<div id="app"></div>`); the script builds the DOM, including every `<a href>`, from `/b/api/jobs?page=N` and
  `/b/api/job/{slug}`. A plain HTTP fetch sees no content and no links. The rendered content root is
  `main.rendered[data-ready]` (set once rendering has finished).
- C: `/c/`, `/c/catalog?page=N` (N = 1..35; `rel=prev`/`rel=next`, first/last and a window of numbered links),
  `/c/item/{slug}`.
- `/robots.txt`: disallows `/private/`, `/admin/`, `/a/secret/`, `/b/secret/`, `/c/secret/`. Every page of A, B
  and C links to its own `/{site}/secret/` and to `/private/notes` (reachable pages that only robots.txt keeps the
  crawler out of, so compliance is observable in the crawl's "skipped" count).
- `/health` returns `ok`.

Every page carries noise for the cleaner: cookie banner, ads (`.ad`), inline `<script>`/`<style>`, `<nav>`, `<aside>`,
`<footer>`. Content lives in `<main>`.

## Determinism

The catalog is generated from fixed seeds, so every start produces identical pages. The first 60 jobs are shared by
sites A, B and C (same title, company, category and reference; location, salary and descriptions differ per site) so
cross-site questions (Phase 2) have answers. The rest differ per site. Sizes: A and B 150 jobs, C 700.
Slugs are `slugified-title-{id}`.

## Mutation API (for versions and incremental re-crawls)

These endpoints sit under `/admin/`, which robots.txt disallows. No auth (test site).

```powershell
# Change 5 jobs of site A (salary +2,500, an extra description paragraph, new ETag and Last-Modified)
Invoke-RestMethod -Method Post "http://localhost:8080/admin/mutate?site=a&count=5"
# Make a job disappear (404 from now on; removed from listings)
Invoke-RestMethod -Method Post "http://localhost:8080/admin/remove?site=a&slug=distant-orchards-108"
# Back to the pristine catalog (also resets chaos counters)
Invoke-RestMethod -Method Post "http://localhost:8080/admin/reset"
```

`mutate` is deterministic: round `r` edits jobs at index `(r*37 + i*11) mod N`. After a mutation, an incremental
crawl sends `If-None-Match` / `If-Modified-Since`, gets 304 for untouched pages and a new version for the edited ones.
Site B has no conditional requests (its shell never changes), so the content hash does the change detection there.

## Chaos lab (`/chaos/`)

The index page links to each case, so the crawler can crawl it as site `chaos-lab`.

| URL | Behaviour |
|---|---|
| `/chaos/ok` | always 200 |
| `/chaos/slow?ms=20000` | answers after `ms` milliseconds (default 20 s, longer than the crawler's timeout) |
| `/chaos/flaky?key=demo&fail=2` | 500 for the first `fail` calls per `key`, then 200 |
| `/chaos/throttle?key=demo&n=3&retryAfter=3` | 429 with `Retry-After: 3` for the first `n` calls per `key`, then 200 |
| `/chaos/always-fail` | always 500 (ends in the dead-letter queue) |
| `/chaos/not-found-gone` | 410 (page marked removed) |
| `/chaos/reset` (GET or POST, not linked) | clears the per-key counters |

Counters live in memory, so run `/chaos/reset` (or `/admin/reset`) before repeating a demo.

## Run on its own

```powershell
dotnet run --project src/Scraper.TestSite    # http://localhost:8080
```

## Fixtures

`tests/Scraper.UnitTests/Fixtures/` holds saved pages generated from this site (`a-job-detail.html`,
`a-job-detail-changed.html` (after `mutate`), `a-category-list.html`, `b-shell.html`, `b-job-detail-rendered.html`
(the DOM after the script ran), `c-catalog-page.html`, `c-item-detail.html`) plus hand-written
`page-with-noise.html`, `robots-sample.txt` and `site-a-expected.json`.
