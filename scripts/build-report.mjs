// Builds docs/report/report.html (diagrams are inline SVG drawn here, no tools needed) and, when Microsoft Edge or
// Chrome is installed, docs/report/report.pdf through its headless print-to-pdf.
//
//   node scripts/build-report.mjs
//
// The benchmark section reads docs/benchmark/results.json and the chart docs/benchmark/throughput.svg.
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { resolve } from 'node:path';

const outDir = 'docs/report';
mkdirSync(outDir, { recursive: true });

// ---------- tiny SVG helpers ----------
const esc = (s) => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
const palette = { blue: ['#dbeafe', '#2563eb'], green: ['#dcfce7', '#16a34a'], amber: ['#fef3c7', '#d97706'], red: ['#fee2e2', '#dc2626'], grey: ['#f3f4f6', '#6b7280'], violet: ['#ede9fe', '#7c3aed'] };

function box(x, y, w, h, lines, color = 'blue', opts = {}) {
  const [fill, stroke] = palette[color];
  const ls = Array.isArray(lines) ? lines : [lines];
  const lh = 16;
  const y0 = y + h / 2 - ((ls.length - 1) * lh) / 2 + 5;
  const rx = opts.round ? h / 2 : 8;
  const shape = opts.diamond
    ? `<polygon points="${x + w / 2},${y} ${x + w},${y + h / 2} ${x + w / 2},${y + h} ${x},${y + h / 2}" fill="${fill}" stroke="${stroke}" stroke-width="1.5"/>`
    : `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${rx}" fill="${fill}" stroke="${stroke}" stroke-width="1.5"/>`;
  return `${shape}${ls.map((t, i) => `<text x="${x + w / 2}" y="${y0 + i * lh}" text-anchor="middle" font-size="12.5"${i === 0 && ls.length > 1 ? ' font-weight="600"' : ''}>${esc(t)}</text>`).join('')}`;
}
function arrow(x1, y1, x2, y2, label = '', opts = {}) {
  const dash = opts.dash ? ' stroke-dasharray="5 4"' : '';
  const mx = (x1 + x2) / 2, my = (y1 + y2) / 2;
  const lab = label ? `<text x="${mx + (opts.dx ?? 0)}" y="${my + (opts.dy ?? -5)}" text-anchor="${opts.anchor ?? 'middle'}" font-size="11.5" fill="#374151" paint-order="stroke" stroke="#fff" stroke-width="4">${esc(label)}</text>` : '';
  return `<line x1="${x1}" y1="${y1}" x2="${x2}" y2="${y2}" stroke="#4b5563" stroke-width="1.6"${dash} marker-end="url(#ah)"/>${lab}`;
}
const poly = (pts, label = '', lx = 0, ly = 0, dash = false) =>
  `<polyline points="${pts.map((p) => p.join(',')).join(' ')}" fill="none" stroke="#4b5563" stroke-width="1.6"${dash ? ' stroke-dasharray="5 4"' : ''} marker-end="url(#ah)"/>${label ? `<text x="${lx}" y="${ly}" font-size="11.5" fill="#374151" paint-order="stroke" stroke="#fff" stroke-width="4">${esc(label)}</text>` : ''}`;
const svg = (w, h, body) => `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${w} ${h}" width="100%" font-family="system-ui, Segoe UI, sans-serif">
<defs><marker id="ah" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M0,0 L10,5 L0,10 z" fill="#4b5563"/></marker></defs>
<rect width="${w}" height="${h}" fill="#fff"/>${body}</svg>`;

// ---------- 1. architecture ----------
const architecture = svg(900, 560, [
  box(20, 20, 150, 50, ['Browser (UI)', 'React + TypeScript'], 'violet'),
  box(20, 90, 150, 50, ['API clients', 'curl / Swagger'], 'violet'),
  box(330, 40, 240, 80, ['Scraper.Api', 'REST /api/v1, JWT, Swagger', 'serves the React build'], 'blue'),
  arrow(170, 45, 330, 65, 'HTTPS'),
  arrow(170, 115, 330, 100),
  box(680, 40, 200, 60, ['Migrator (one-shot)', 'EF migrations, seed users'], 'grey'),
  box(150, 200, 200, 60, ['RabbitMQ', 'queue per site, retry (TTL), DLQ'], 'amber'),
  box(400, 200, 200, 60, ['Redis', 'seen set, rate limit, heartbeats'], 'red'),
  box(650, 200, 200, 60, ['PostgreSQL', 'documents, versions, jobs'], 'green'),
  arrow(400, 120, 270, 200, 'seed URLs', { dx: -30 }),
  arrow(450, 120, 480, 200, 'health'),
  arrow(500, 120, 740, 200, 'read / write', { dx: 40 }),
  arrow(780, 100, 780, 200, 'schema', { dash: true, dx: 28, dy: 0 }),
  '<rect x="200" y="340" width="680" height="120" rx="10" fill="#f9fafb" stroke="#9ca3af" stroke-dasharray="6 4"/>',
  '<text x="216" y="360" font-size="12.5" font-weight="600">Workers: stateless containers, docker compose --scale worker=N</text>',
  box(220, 375, 140, 60, ['Worker 1', 'HttpClient / Playwright'], 'blue'),
  box(380, 375, 140, 60, ['Worker 2'], 'blue'),
  box(540, 375, 140, 60, ['Worker 3'], 'blue'),
  box(700, 375, 160, 60, ['Worker N', 'prefetch 2 jobs each'], 'blue'),
  arrow(250, 340, 250, 260, 'consume, ack', { dx: 52, dy: 0 }),
  arrow(500, 340, 500, 260, 'seen set, tokens', { dx: 56, dy: 0 }),
  arrow(750, 340, 750, 260, 'upsert version', { dx: 56, dy: 0 }),
  box(20, 330, 160, 100, ['Autoscaler (optional)', 'queue length from', '/health, scale N'], 'violet'),
  arrow(180, 390, 200, 390, '', { dash: true }),
  box(330, 500, 240, 50, ['Target sites over HTTPS', 'robots.txt, 1 req/s per host'], 'grey'),
  arrow(500, 460, 450, 500, 'fetch'),
].join(''));

// ---------- 2. life of a URL ----------
const urlLife = svg(900, 660, [
  box(330, 10, 240, 40, 'Frontier: URL discovered or seeded', 'blue', { round: true }),
  box(310, 75, 280, 44, ['Normalize URL', 'scope: host, include/exclude'], 'blue'),
  arrow(450, 50, 450, 75),
  box(330, 145, 240, 60, ['In Redis seen set?', 'SADD is atomic'], 'amber', { diamond: true }),
  arrow(450, 119, 450, 145),
  box(40, 160, 150, 34, 'drop (already queued)', 'grey', { round: true }),
  arrow(330, 175, 190, 177, 'yes'),
  box(330, 235, 240, 44, ['Publish job', 'RabbitMQ crawl.jobs'], 'amber'),
  arrow(450, 205, 450, 235, 'no'),
  box(330, 305, 240, 44, ['Worker consumes (prefetch 2)', 'record Processing'], 'blue'),
  arrow(450, 279, 450, 305),
  box(330, 375, 240, 60, ['robots.txt allows?', 'cached in Redis'], 'amber', { diamond: true }),
  arrow(450, 349, 450, 375),
  box(40, 390, 170, 34, 'Skipped (robots)', 'grey', { round: true }),
  arrow(330, 405, 210, 407, 'no'),
  box(330, 465, 240, 44, ['Take a token: Redis bucket', 'wait until the host allows'], 'red'),
  arrow(450, 435, 450, 465, 'yes'),
  box(330, 535, 240, 44, ['Fetch: HttpClient or Playwright', 'If-None-Match / If-Modified-Since'], 'blue'),
  arrow(450, 509, 450, 535),
  box(650, 530, 220, 54, ['Failure, 429, 5xx, timeout', 'backoff + jitter, Retry-After'], 'red'),
  arrow(570, 557, 650, 557, 'error'),
  box(650, 440, 220, 54, ['Retry queue (TTL), then back', 'to crawl.jobs'], 'amber'),
  arrow(760, 530, 760, 494),
  poly([[760, 440], [760, 327], [570, 327]], 'attempt < max', 700, 400, true),
  box(650, 340, 220, 44, ['attempts == max: dead letter', 'DLQ record + admin retry'], 'red'),
  box(40, 535, 230, 44, ['304: unchanged, touch LastSeen', '(no new version)'], 'green'),
  arrow(330, 557, 270, 557, '304'),
  box(330, 600, 240, 34, 'Parse (AngleSharp) + clean + validate', 'blue'),
  arrow(450, 579, 450, 600, '200'),
  box(610, 590, 270, 50, ['Hash the content', 'same: unchanged; differs: new version'], 'green'),
  arrow(570, 617, 610, 617),
  box(40, 590, 250, 50, ['New links go to the frontier', '(depth + 1), back to the top'], 'blue'),
  arrow(330, 617, 290, 617, ''),
].join(''));

// ---------- 3. crash recovery sequence ----------
const lanes = [['RabbitMQ', 110], ['Worker A', 290], ['Worker B', 470], ['Redis', 650], ['PostgreSQL', 810]];
const seq = [];
for (const [name, x] of lanes) {
  seq.push(box(x - 55, 10, 110, 34, name, name === 'Worker A' ? 'red' : 'blue'));
  seq.push(`<line x1="${x}" y1="44" x2="${x}" y2="500" stroke="#9ca3af" stroke-dasharray="4 4"/>`);
}
const lx = Object.fromEntries(lanes.map(([n, x]) => [n, x]));
const msg = (from, to, y, text, dash = false) => `<line x1="${lx[from]}" y1="${y}" x2="${lx[to]}" y2="${y}" stroke="#374151" stroke-width="1.6"${dash ? ' stroke-dasharray="5 4"' : ''} marker-end="url(#ah)"/><text x="${(lx[from] + lx[to]) / 2}" y="${y - 6}" text-anchor="middle" font-size="11.5" paint-order="stroke" stroke="#fff" stroke-width="4">${esc(text)}</text>`;
seq.push(
  msg('RabbitMQ', 'Worker A', 80, 'deliver job U (unacked)'),
  msg('Worker A', 'Redis', 115, 'take rate-limit token'),
  msg('Worker A', 'PostgreSQL', 150, 'mark U Processing'),
  `<text x="${lx['Worker A']}" y="190" text-anchor="middle" font-size="22" fill="#dc2626">✕</text><text x="${lx['Worker A'] + 18}" y="190" font-size="12" fill="#dc2626">docker kill: no ack, connection drops</text>`,
  msg('RabbitMQ', 'RabbitMQ', 230, ''),
  `<text x="${lx['RabbitMQ'] + 10}" y="232" font-size="11.5" fill="#374151">channel closed: U requeued (redelivered=true)</text>`,
  msg('RabbitMQ', 'Worker B', 275, 'redeliver job U'),
  msg('Worker B', 'PostgreSQL', 315, 'upsert page and version (idempotent on url hash)'),
  msg('Worker B', 'Redis', 350, 'links: SADD seen set (only new ones queue)'),
  msg('Worker B', 'RabbitMQ', 390, 'ack U'),
  msg('Worker B', 'PostgreSQL', 425, 'mark U Succeeded, crawl counters'),
  `<text x="450" y="480" text-anchor="middle" font-size="12" fill="#16a34a">Result: exactly one stored page and version for U, no lost URL, no duplicate</text>`,
);
const crash = svg(900, 510, seq.join(''));

// ---------- 4. data model ----------
function entity(x, y, name, rows, color = 'blue') {
  const [fill, stroke] = palette[color];
  const h = 34 + rows.length * 16;
  return `<rect x="${x}" y="${y}" width="220" height="${h}" rx="6" fill="#fff" stroke="${stroke}" stroke-width="1.5"/><rect x="${x}" y="${y}" width="220" height="24" rx="6" fill="${fill}" stroke="${stroke}" stroke-width="1.5"/><text x="${x + 110}" y="${y + 17}" text-anchor="middle" font-weight="600" font-size="12.5">${esc(name)}</text>${rows.map((r, i) => `<text x="${x + 8}" y="${y + 42 + i * 16}" font-size="11.5">${esc(r)}</text>`).join('')}`;
}
const model = svg(900, 520, [
  entity(20, 20, 'Crawl', ['id (PK)', 'site_key, mode, status', 'max_pages, max_depth', 'started_at, finished_at', 'limit_reached'], 'blue'),
  entity(20, 190, 'CrawlUrl (one job per URL)', ['id (PK)', 'crawl_id (FK)', 'url, url_hash, depth', 'status, attempts, outcome', 'http_status, last_error'], 'amber'),
  entity(300, 20, 'Page', ['id (PK)', 'site_key, url, url_hash (unique)', 'status: Active / Removed', 'current_version_no', 'content_hash, etag, last_modified', 'first_seen, last_seen, removed_at'], 'green'),
  entity(300, 200, 'PageVersion', ['id (PK)', 'page_id (FK), version_no', 'title, blocks (jsonb), fields (jsonb)', 'plain_text + tsvector (GIN)', 'content_hash, crawl_id, crawled_at'], 'green'),
  entity(300, 370, 'PageLink', ['page_version_id (FK)', 'target_url, target_url_hash', 'text'], 'green'),
  entity(580, 20, 'RawPage', ['id (PK)', 'crawl_id, page_id', 'url, status_code, etag', 'html (verbatim)', 'fetched_at, fetch_duration_ms'], 'grey'),
  entity(580, 190, 'DeadLetter (failed N times)', ['id (PK)', 'crawl_id, url, depth', 'attempts, last_error', 'status, failed_at, retried_at'], 'red'),
  entity(580, 350, 'User / RefreshToken', ['email, password_hash, role, active', 'token_hash, expires, revoked'], 'violet'),
  arrow(130, 134, 130, 190, '1 : n', { dx: 22 }),
  arrow(240, 77, 300, 77, 'last_crawl', { dy: -6 }),
  arrow(410, 156, 410, 200, '1 : n', { dx: 24 }),
  arrow(410, 316, 410, 370, '1 : n', { dx: 24 }),
  arrow(580, 77, 520, 77, 'page_id', { dy: -6 }),
].join(''));

// ---------- numbers ----------
let bench = { results: [], meta: {} };
try { bench = JSON.parse(readFileSync('docs/benchmark/results.json', 'utf8')); } catch {}
let chart = '';
try { chart = readFileSync('docs/benchmark/throughput.svg', 'utf8'); } catch {}
const benchRows = bench.results.map((r) => `<tr><td>${r.workers}</td><td>${r.seconds}</td><td>${r.pagesPerMinute}</td><td>${r.speedup}x</td><td>${Math.round(r.efficiency * 100)}%</td></tr>`).join('');

const tech = [
  ['.NET 11, Clean Architecture, CQRS + MediatR', 'Layers keep fetching, parsing and storage swappable; commands/queries and the Result type keep handlers small and testable.', 'Minimal APIs with logic in endpoints: faster to start, but the crawl rules would end up mixed with HTTP code.'],
  ['RabbitMQ, one queue per site', 'A queue per site, consumed by every worker, keeps a slow site from delaying the others. Acks give at-least-once delivery, so a killed worker\'s job is redelivered. TTL queues give delayed retry, a dead-letter exchange gives the DLQ.', 'A single shared queue (simpler, but one large crawl blocked the others, seen in practice), or Redis lists/streams: fewer moving parts, but retry delay, dead-lettering and unacked redelivery would be hand-built.'],
  ['PostgreSQL 17 + tsvector/GIN', 'One store for documents, versions and jobs with transactions; jsonb keeps the block structure; built-in full-text search.', 'MongoDB for documents plus Elasticsearch for search: more infrastructure for a corpus this size.'],
  ['Redis (seen set, token bucket, robots cache, heartbeats)', 'Shared fast state across workers: atomic SADD for de-duplication, a Lua token bucket gives one site-wide rate however many workers run.', 'Per-worker in-memory limiters: simple, but N workers would send N times the allowed rate to a site.'],
  ['AngleSharp, selectors only', 'Real HTML5 parser with CSS selectors; extraction is declared in config/sites.json, so adding a site needs no code. The brief forbids AI extraction.', 'HtmlAgilityPack (XPath, lenient but less standards-faithful) or regexes on HTML (brittle).'],
  ['HttpClient + Playwright (per site)', 'Static pages never pay for a browser; JavaScript pages render in headless Chromium and wait for a selector.', 'Always using a browser: simpler code, but 10-50x slower and heavier for static pages.'],
  ['React + TypeScript (Vite), served by the API', 'Typed UI in one origin, so no CORS setup and one container less.', 'Server-rendered Razor pages: fewer build steps, but a weaker live dashboard (charts, polling).'],
];

const sitesTable = [
  ['We Work Remotely', 'weworkremotely.com', 'Allows crawling (no scraping rules)', 'Terms (/terms-and-conditions): no clause on automated access, no attribution requirement', '1 req/s, Http', 'Listings, categories, job pages'],
  ['Arbeitnow', 'arbeitnow.com', 'Allows crawling', 'Terms (/terms): personal, non-commercial use licence, no copying/mirroring; no scraping clause. Used for a non-commercial academic project; data is not republished. API link-back applies to the API only', '0.5 req/s (429 at 1 req/s), Http, capped at 50 listing pages', 'Up to 50 listing pages and their job pages (700 pages per crawl)'],
  ['Remote OK', 'remoteok.com', 'Crawl-delay: 1; disallows ?action=get_jobs, /l/, /@, ?tags; AI-training content signal respected (data is not used for training)', 'Terms page could not be retrieved at review time; API notice asks for a followed link back to Remote OK, which the README and sample data credit', '1 req/s, headless browser', 'Dev job listing and job pages'],
];

const css = `body{font:14px/1.55 system-ui,Segoe UI,sans-serif;color:#111827;max-width:960px;margin:0 auto;padding:24px}h1{font-size:28px;margin:0 0 4px}h2{margin-top:34px;border-bottom:2px solid #e5e7eb;padding-bottom:4px;break-after:avoid}h3{margin-bottom:4px}table{border-collapse:collapse;width:100%;margin:10px 0;font-size:12.5px}th,td{border:1px solid #d1d5db;padding:6px 8px;text-align:left;vertical-align:top}th{background:#f3f4f6}.fig{margin:12px 0;break-inside:avoid}.cap{color:#6b7280;font-size:12px;margin-top:2px}code{background:#f3f4f6;padding:1px 4px;border-radius:3px}.sub{color:#6b7280}@media print{h2{break-before:auto}body{padding:0}}`;

const html = `<!doctype html><html lang="en"><head><meta charset="utf-8"><title>Distributed Web Scraper - Phase 1 report</title><style>${css}</style></head><body>
<h1>Distributed Web Scraper, Phase 1</h1>
<div class="sub">Crawling, queuing and distributed workers. Report generated ${new Date().toISOString().slice(0, 10)}.</div>

<h2>1. What was built</h2>
<p>A fault-tolerant crawler: stateless workers consume URL jobs from RabbitMQ, share a polite per-host rate limit and a de-duplication set in Redis, render JavaScript pages with Playwright when a site needs it, and store cleaned, structured, versioned documents in PostgreSQL with full-text search. An authenticated REST API and a React UI expose crawls, jobs, documents, versions, diffs, search, the dead-letter queue and live metrics. Extraction is selector-based only (no AI), per site, from <code>config/sites.json</code>.</p>
<p>Real sites: <b>We Work Remotely</b> (static HTML), <b>Arbeitnow</b> (paginated listing plus detail pages) and <b>Remote OK</b> (JavaScript-rendered). A local test site with the three site types and a failure-injection lab is used for demos and the benchmark.</p>

<h2>2. Architecture</h2>
<div class="fig">${architecture}<div class="cap">Figure 1. Components. Workers only share RabbitMQ, PostgreSQL and Redis, so they scale by running more containers.</div></div>

<h2>3. Life of a URL</h2>
<div class="fig">${urlLife}<div class="cap">Figure 2. A URL from discovery to a stored version, with the skip, retry, dead-letter and unchanged paths.</div></div>

<h2>4. Crash recovery</h2>
<div class="fig">${crash}<div class="cap">Figure 3. A worker is killed mid-job. RabbitMQ never received the ack, so it redelivers; the upsert is keyed on the URL hash, so the retry cannot create a duplicate.</div></div>

<h2>5. Data model</h2>
<div class="fig">${model}<div class="cap">Figure 4. Tables. A page keeps every version; the current version is a pointer. Raw HTML is stored verbatim next to the cleaned document.</div></div>

<h2>6. Technology choices</h2>
<table><tr><th>Choice</th><th>Why</th><th>Rejected alternative</th></tr>${tech.map((r) => `<tr><td>${esc(r[0])}</td><td>${esc(r[1])}</td><td>${esc(r[2])}</td></tr>`).join('')}</table>

<h2>7. Benchmark: scaling workers</h2>
<p>The same ${bench.results[0]?.pages ?? '700+'} pages of the local test site (<code>${bench.meta.site ?? 'bookhaven-catalog'}</code>) were crawled with different numbers of workers. The test site adds ${bench.meta.latencyMs ?? 300} ms of latency per page to behave like a slow origin; each worker runs 2 jobs at once.</p>
<table><tr><th>Workers</th><th>Time (s)</th><th>Pages / min</th><th>Speedup</th><th>Efficiency</th></tr>${benchRows}</table>
<div class="fig">${chart}<div class="cap">Figure 5. Measured throughput against the ideal linear speedup.</div></div>
<p><b>Where the speedup stops.</b> See the README section "Benchmark" for the analysis: the shared per-site rate limit is a hard ceiling by design (workers must not exceed it together), and before it, the crawl has a serial part (listing pages must be fetched before the items they link to are known) plus fixed costs per job (database writes, queue round trips).</p>

<h2>8. Compliance</h2>
<table><tr><th>Site</th><th>Host</th><th>robots.txt</th><th>Terms of use</th><th>Rate</th><th>Scope</th></tr>${sitesTable.map((r) => `<tr>${r.map((c) => `<td>${esc(c)}</td>`).join('')}</tr>`).join('')}</table>
<p>Every URL is checked against the site's robots.txt before it is fetched; the User-Agent names the bot and gives a contact address; nothing behind a login, paywall or bot check is crawled, and no protection is bypassed. Remote OK data shown anywhere carries a link back to <code>https://remoteok.com</code> as the source.</p>

<h2>9. Known limits</h2>
<ul><li>Remote OK's terms of service could not be retrieved when reviewed (the /terms URL returned 404); only its robots.txt and API notice were available.</li>
<li>Behind a TLS-inspecting corporate proxy the containers need the proxy root CA (documented in the README, local override only).</li>
<li>Listing pages of job boards change constantly, so incremental crawls of them always show changes.</li><li>Each site has its own queue and every worker consumes all of them, so a slow site never delays another one.</li><li>Arbeitnow answered 429 at 1 req/s and is crawled at 0.5 req/s; a few We Work Remotely pages answer 403 and are not retried.</li></ul>
</body></html>`;

writeFileSync(`${outDir}/report.html`, html);
console.log(`Wrote ${outDir}/report.html`);

const browsers = [
  'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
  'C:/Program Files/Microsoft/Edge/Application/msedge.exe',
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  '/usr/bin/google-chrome',
  '/usr/bin/chromium',
].filter(existsSync);
if (browsers.length) {
  const pdf = resolve(outDir, 'report.pdf');
  execFileSync(browsers[0], ['--headless=new', '--disable-gpu', '--no-pdf-header-footer', `--print-to-pdf=${pdf}`, pathToFileURL(resolve(outDir, 'report.html')).href], { stdio: 'ignore' });
  console.log(`Wrote ${outDir}/report.pdf`);
} else {
  console.log('No Edge/Chrome found: open report.html and print it to PDF.');
}
