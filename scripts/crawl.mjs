// Start one crawl and wait for it:  node scripts/crawl.mjs <site> [maxPages] [Full|Incremental]
// Reads SEED_ADMIN_EMAIL / SEED_ADMIN_PASSWORD from the environment or from .env.
import { readFileSync } from 'node:fs';
try {
  for (const l of readFileSync(new URL('../.env', import.meta.url), 'utf8').split(/\r?\n/)) {
    const m = l.match(/^([A-Z_]+)=(.*)$/);
    if (m && !(m[1] in process.env)) process.env[m[1]] = m[2];
  }
} catch {}
const base = process.env.API_URL ?? 'http://localhost:8080';
const [site, maxPages, mode = 'Full'] = process.argv.slice(2);
const call = async (path, init = {}, token) => {
  const res = await fetch(`${base}/api/v1${path}`, { ...init, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) } });
  const body = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(`${path} -> ${res.status} ${JSON.stringify(body)}`);
  return body.payload ?? body;
};
// Access tokens last 15 minutes and real-site crawls take longer, so log in again for every call.
const login = async () => (await call('/auth/login', { method: 'POST', body: JSON.stringify({ email: process.env.SEED_ADMIN_EMAIL, password: process.env.SEED_ADMIN_PASSWORD }) })).accessToken;
let accessToken = await login();
const crawl = await call('/crawls', { method: 'POST', body: JSON.stringify({ site, mode, maxPages: maxPages ? Number(maxPages) : undefined }) }, accessToken);
const id = crawl.id ?? crawl.crawl?.id;
console.log('crawl', id);
const t0 = Date.now();
for (;;) {
  await new Promise((r) => setTimeout(r, 3000));
  accessToken = await login();
  const { crawl: c } = await call(`/crawls/${id}`, {}, accessToken);
  const n = c.counts;
  console.log(`[${Math.round((Date.now() - t0) / 1000)}s] ${c.status} total=${n.total} ok=${n.succeeded} new=${n.newPages} failed=${n.failed} dead=${n.dead} skipped=${n.skipped}`);
  if (!['Running', 'Pending', 'Queued'].includes(c.status)) break;
}
