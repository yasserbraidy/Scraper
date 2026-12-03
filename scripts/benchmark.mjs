// Scaling benchmark: crawl the same 500+ pages of the local test site with 1, 2, 4 (and 8) workers and report
// wall time, pages per minute and speedup, as JSON, Markdown and an SVG chart.
//
//   node scripts/benchmark.mjs
//
// Environment (all optional):
//   BENCH_WORKERS     comma list of worker counts            default 1,2,4,8
//   BENCH_LATENCY_MS  artificial latency per test-site page  default 300 (simulates a slow origin)
//   BENCH_SITE        configured site key to crawl           default bookhaven-catalog (736 pages)
//   BENCH_OUT         output directory                       default docs/benchmark
//   API_URL / TESTSITE_ADMIN_URL                             default http://localhost:8080 / http://localhost:8081
//
// It uses `docker compose` to scale the worker service and to restart the test site with the latency, so run it
// from the repository root with the stack already up (docker compose up -d). Only the local test site is crawled.
import { execFileSync } from 'node:child_process';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';

try {
  for (const l of readFileSync(new URL('../.env', import.meta.url), 'utf8').split(/\r?\n/)) {
    const m = l.match(/^([A-Z_]+)=(.*)$/);
    if (m && !(m[1] in process.env)) process.env[m[1]] = m[2];
  }
} catch {}

const api = process.env.API_URL ?? 'http://localhost:8080';
const testsite = process.env.TESTSITE_ADMIN_URL ?? `http://localhost:${process.env.TESTSITE_PORT ?? 8081}`;
const workerCounts = (process.env.BENCH_WORKERS ?? '1,2,4,8').split(',').map(Number);
const latency = Number(process.env.BENCH_LATENCY_MS ?? 300);
const site = process.env.BENCH_SITE ?? 'bookhaven-catalog';
const outDir = process.env.BENCH_OUT ?? 'docs/benchmark';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const compose = (args, env = {}) =>
  execFileSync('docker', ['compose', ...args], { stdio: ['ignore', 'pipe', 'pipe'], env: { ...process.env, ...env } }).toString();

const call = async (path, init = {}, token) => {
  const res = await fetch(`${api}/api/v1${path}`, {
    ...init,
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
  });
  const body = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(`${path} -> ${res.status} ${JSON.stringify(body)}`);
  return body.payload ?? body;
};

const { accessToken } = await call('/auth/login', {
  method: 'POST',
  body: JSON.stringify({ email: process.env.SEED_ADMIN_EMAIL, password: process.env.SEED_ADMIN_PASSWORD }),
});

async function crawlOnce() {
  const started = Date.now();
  const crawl = await call('/crawls', { method: 'POST', body: JSON.stringify({ site, mode: 'Full' }) }, accessToken);
  const id = crawl.id ?? crawl.crawl?.id;
  for (;;) {
    await sleep(500);
    const { crawl: c } = await call(`/crawls/${id}`, {}, accessToken);
    if (c.status !== 'Running') return { seconds: (Date.now() - started) / 1000, counts: c.counts, status: c.status };
  }
}

console.log(`Restarting the test site with ${latency} ms latency`);
compose(['up', '-d', '--no-deps', '--force-recreate', 'testsite'], { TESTSITE_LATENCY_MS: String(latency) });
await sleep(4000);
await fetch(`${testsite}/admin/reset`, { method: 'POST' });

const results = [];
let warm = false;
for (const n of workerCounts) {
  console.log(`\n== ${n} worker(s) ==`);
  compose(['up', '-d', '--no-recreate', '--scale', `worker=${n}`, 'worker']);
  await sleep(8000); // let the consumers attach

  if (!warm) {
    // Warm-up run (not measured) so every measured run starts from the same state: all pages already stored.
    console.log('warm-up crawl (not measured)');
    await crawlOnce();
    warm = true;
  }

  const r = await crawlOnce();
  const pages = r.counts.total;
  const pagesPerMinute = (pages / r.seconds) * 60;
  results.push({ workers: n, seconds: +r.seconds.toFixed(1), pages, failed: r.counts.failed + r.counts.dead, pagesPerMinute: +pagesPerMinute.toFixed(0) });
  console.log(`${n} worker(s): ${pages} pages in ${r.seconds.toFixed(1)} s = ${pagesPerMinute.toFixed(0)} pages/min (failed ${r.counts.failed + r.counts.dead})`);
}

const base = results[0];
for (const r of results) {
  r.speedup = +(base.seconds / r.seconds).toFixed(2);
  r.efficiency = +(r.speedup / (r.workers / base.workers)).toFixed(2);
}

mkdirSync(outDir, { recursive: true });
const meta = { site, latencyMs: latency, prefetchPerWorker: 2, date: new Date().toISOString() };
writeFileSync(`${outDir}/results.json`, JSON.stringify({ meta, results }, null, 2));

const md = [
  `Site \`${site}\`, ${base.pages} pages per run, ${latency} ms artificial latency per page, 2 concurrent jobs per worker.`,
  '',
  '| Workers | Time (s) | Pages / min | Speedup | Efficiency |',
  '|---:|---:|---:|---:|---:|',
  ...results.map((r) => `| ${r.workers} | ${r.seconds} | ${r.pagesPerMinute} | ${r.speedup}x | ${Math.round(r.efficiency * 100)}% |`),
  '',
].join('\n');
writeFileSync(`${outDir}/results.md`, md);
console.log(`\n${md}`);

// ---- SVG chart (no dependencies): pages per minute vs workers, with the ideal linear line ----
const W = 640, H = 380, L = 70, R = 30, T = 50, B = 60;
const maxX = Math.max(...results.map((r) => r.workers));
const maxY = Math.max(...results.map((r) => r.pagesPerMinute), base.pagesPerMinute * maxX) * 1.05;
const x = (w) => L + ((W - L - R) * w) / maxX;
const y = (v) => H - B - ((H - T - B) * v) / maxY;
const ideal = results.map((r) => `${x(r.workers)},${y(base.pagesPerMinute * (r.workers / base.workers))}`).join(' ');
const real = results.map((r) => `${x(r.workers)},${y(r.pagesPerMinute)}`).join(' ');
const ticks = [0, 0.25, 0.5, 0.75, 1].map((f) => Math.round((maxY * f) / 100) * 100);
const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${W} ${H}" font-family="system-ui, sans-serif" font-size="13">
<rect width="${W}" height="${H}" fill="#fff"/>
<text x="${W / 2}" y="26" text-anchor="middle" font-size="16" font-weight="600">Crawl throughput vs number of workers</text>
<text x="${W / 2}" y="42" text-anchor="middle" fill="#555">${base.pages} pages, ${latency} ms per page, ${site}</text>
${ticks.map((t) => `<line x1="${L}" x2="${W - R}" y1="${y(t)}" y2="${y(t)}" stroke="#e5e7eb"/><text x="${L - 8}" y="${y(t) + 4}" text-anchor="end" fill="#555">${t}</text>`).join('\n')}
<polyline points="${ideal}" fill="none" stroke="#9ca3af" stroke-width="2" stroke-dasharray="6 5"/>
<polyline points="${real}" fill="none" stroke="#2563eb" stroke-width="3"/>
${results.map((r) => `<circle cx="${x(r.workers)}" cy="${y(r.pagesPerMinute)}" r="5" fill="#2563eb"/><text x="${x(r.workers)}" y="${y(r.pagesPerMinute) - 10}" text-anchor="middle" font-weight="600">${r.pagesPerMinute}</text><text x="${x(r.workers)}" y="${H - B + 20}" text-anchor="middle" fill="#555">${r.workers}</text>`).join('\n')}
<text x="${(L + W - R) / 2}" y="${H - 14}" text-anchor="middle" fill="#555">workers</text>
<text x="18" y="${(T + H - B) / 2}" text-anchor="middle" fill="#555" transform="rotate(-90 18 ${(T + H - B) / 2})">pages per minute</text>
<line x1="${W - 230}" x2="${W - 200}" y1="${T + 12}" y2="${T + 12}" stroke="#2563eb" stroke-width="3"/><text x="${W - 194}" y="${T + 16}">measured</text>
<line x1="${W - 230}" x2="${W - 200}" y1="${T + 32}" y2="${T + 32}" stroke="#9ca3af" stroke-width="2" stroke-dasharray="6 5"/><text x="${W - 194}" y="${T + 36}">ideal (linear)</text>
</svg>
`;
writeFileSync(`${outDir}/throughput.svg`, svg);
console.log(`Wrote ${outDir}/results.json, results.md and throughput.svg`);

// Leave the stack as it was: no artificial latency, two workers.
compose(['up', '-d', '--no-deps', '--force-recreate', 'testsite'], { TESTSITE_LATENCY_MS: '0' });
compose(['up', '-d', '--no-recreate', '--scale', 'worker=2', 'worker']);
