// End-to-end smoke test against a running stack:  node scripts/smoke.mjs [baseUrl] [email] [password]
// Logs in as admin, starts a crawl for every configured site, waits for them to finish and prints the counters.
const base = process.argv[2] ?? 'http://localhost:8080';
const email = process.argv[3] ?? process.env.SEED_ADMIN_EMAIL ?? 'admin@example.com';
const password = process.argv[4] ?? process.env.SEED_ADMIN_PASSWORD;
if (!password) throw new Error('Pass the admin password as argv[4] or SEED_ADMIN_PASSWORD');

const call = async (path, init = {}, token) => {
  const res = await fetch(`${base}/api/v1${path}`, {
    ...init,
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
  });
  const body = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(`${path} -> ${res.status} ${JSON.stringify(body)}`);
  return body.payload ?? body;
};

const { accessToken } = await call('/auth/login', { method: 'POST', body: JSON.stringify({ email, password }) });
const sites = await call('/sites', {}, accessToken);
const mode = process.env.CRAWL_MODE ?? 'Full';
const started = [];
const only = process.env.SITES?.split(',');
for (const s of sites.filter((x) => !only || only.includes(x.key))) {
  const crawl = await call('/crawls', { method: 'POST', body: JSON.stringify({ site: s.key, mode }) }, accessToken);
  console.log(`started ${s.key}: ${crawl.id ?? JSON.stringify(crawl)}`);
  started.push({ site: s.key, id: crawl.id ?? crawl.crawl?.id });
}

const done = new Set();
const t0 = Date.now();
while (done.size < started.length) {
  await new Promise((r) => setTimeout(r, 3000));
  for (const { site, id } of started) {
    if (done.has(id)) continue;
    const { crawl } = await call(`/crawls/${id}`, {}, accessToken);
    const c = crawl.counts;
    console.log(`[${Math.round((Date.now() - t0) / 1000)}s] ${site} ${crawl.status} total=${c.total} ok=${c.succeeded} new=${c.newPages} changed=${c.changedPages} unchanged=${c.unchangedPages} skipped=${c.skipped} failed=${c.failed} dead=${c.dead}`);
    if (!['Running', 'Pending', 'Queued'].includes(crawl.status)) done.add(id);
  }
}
console.log('all crawls finished');

// Fail (exit 1) when a crawl fetched nothing or pages were dead-lettered, so CI notices a broken pipeline.
let bad = 0;
for (const { site, id } of started) {
  const { crawl } = await call(`/crawls/${id}`, {}, accessToken);
  const c = crawl.counts;
  if (c.succeeded === 0 || c.dead > 0) {
    console.error(`FAIL ${site}: succeeded=${c.succeeded} dead=${c.dead}`);
    bad++;
  }
}
process.exit(bad ? 1 : 0);
