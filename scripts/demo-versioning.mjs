// Versioning demo on the local test site:
//   full crawl -> edit pages on the test site -> incremental re-crawl -> edit again -> incremental re-crawl
// and prints a block-level diff of one edited document. Run with the compose stack up.
//
//   node scripts/demo-versioning.mjs [siteKey=bookhaven-static] [sitePrefix=a]
import { readFileSync } from 'node:fs';

try {
  for (const l of readFileSync(new URL('../.env', import.meta.url), 'utf8').split(/\r?\n/)) {
    const m = l.match(/^([A-Z_]+)=(.*)$/);
    if (m && !(m[1] in process.env)) process.env[m[1]] = m[2];
  }
} catch {}

const api = process.env.API_URL ?? 'http://localhost:8080';
const testsite = process.env.TESTSITE_ADMIN_URL ?? `http://localhost:${process.env.TESTSITE_PORT ?? 8081}`;
const site = process.argv[2] ?? 'bookhaven-static';
const prefix = process.argv[3] ?? 'a';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const call = async (path, init = {}, token) => {
  const res = await fetch(`${api}/api/v1${path}`, {
    ...init,
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
  });
  const body = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(`${path} -> ${res.status} ${JSON.stringify(body)}`);
  return body.payload ?? body;
};
const { accessToken: token } = await call('/auth/login', {
  method: 'POST',
  body: JSON.stringify({ email: process.env.SEED_ADMIN_EMAIL, password: process.env.SEED_ADMIN_PASSWORD }),
});

async function crawl(mode) {
  const started = await call('/crawls', { method: 'POST', body: JSON.stringify({ site, mode }) }, token);
  const id = started.id ?? started.crawl?.id;
  for (;;) {
    await sleep(1000);
    const { crawl: c } = await call(`/crawls/${id}`, {}, token);
    if (c.status !== 'Running') {
      const n = c.counts;
      console.log(`  ${mode} crawl: ${n.total} pages, new=${n.newPages} changed=${n.changedPages} unchanged=${n.unchangedPages} failed=${n.failed + n.dead}`);
      return n;
    }
  }
}
const mutate = (count) => fetch(`${testsite}/admin/mutate?site=${prefix}&count=${count}`, { method: 'POST' });

console.log('1. pristine test site, full crawl');
await fetch(`${testsite}/admin/reset`, { method: 'POST' });
await crawl('Full');

console.log('2. edit 5 books (price, extra paragraph), incremental re-crawl');
await mutate(5);
await crawl('Incremental');

console.log('3. edit 5 more books (a second round touches different ones), incremental re-crawl');
await mutate(5);
await crawl('Incremental');

console.log('4. the changes feed');
const changes = await call(`/changes?site=${site}&kind=Changed&pageSize=20`, {}, token);
for (const c of changes.items ?? []) console.log(`  ${c.kind} v${c.previousVersionNo} -> v${c.versionNo} ${c.url}`);

const all = [];
for (let page = 1; ; page++) {
  const r = await call(`/documents?site=${site}&pageSize=100&page=${page}`, {}, token);
  all.push(...r.items);
  if (page >= r.totalPages) break;
}
const changed = all.filter((d) => d.version > 1).sort((a, b) => b.version - a.version);
console.log(`\n${changed.length} document(s) now have more than one version`);
if (changed[0]) {
  const d = changed[0];
  console.log(`\nDiff of ${d.url} (v${d.version - 1} -> v${d.version}):`);
  const diff = await call(`/documents/${d.id}/diff`, {}, token);
  console.log(`(the document with the most versions: ${d.version})`);
  console.log(JSON.stringify(diff, null, 2).slice(0, 2500));
}
