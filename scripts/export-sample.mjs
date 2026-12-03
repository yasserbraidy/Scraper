// Sample data export: at least N cleaned documents per site (all versions of each), as NDJSON files.
//
//   node scripts/export-sample.mjs [outDir=docs/sample-data] [perSite=120]
//
// Uses the admin-only GET /api/v1/export/documents?site=<key> stream. Documents that have several versions are
// kept first so every file shows versioning; the rest are filled up to perSite in the order the API returns them.
// Also writes docs/sample-data/README.md with a per-site summary.
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';

try {
  for (const l of readFileSync(new URL('../.env', import.meta.url), 'utf8').split(/\r?\n/)) {
    const m = l.match(/^([A-Z_]+)=(.*)$/);
    if (m && !(m[1] in process.env)) process.env[m[1]] = m[2];
  }
} catch {}

const api = process.env.API_URL ?? 'http://localhost:8080';
const outDir = process.argv[2] ?? 'docs/sample-data';
const perSite = Number(process.argv[3] ?? 120);
const sites = (process.env.EXPORT_SITES ?? 'weworkremotely,arbeitnow,remoteok,bookhaven-static,bookhaven-js,bookhaven-catalog').split(',');

const login = await fetch(`${api}/api/v1/auth/login`, {
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ email: process.env.SEED_ADMIN_EMAIL, password: process.env.SEED_ADMIN_PASSWORD }),
}).then((r) => r.json());
const token = (login.payload ?? login).accessToken;

mkdirSync(outDir, { recursive: true });
const summary = [];

for (const site of sites) {
  const res = await fetch(`${api}/api/v1/export/documents?site=${encodeURIComponent(site)}`, { headers: { Authorization: `Bearer ${token}` } });
  if (!res.ok) throw new Error(`export ${site} -> ${res.status}`);
  const docs = (await res.text()).split('\n').filter(Boolean).map((l) => JSON.parse(l));
  const active = docs.filter((d) => d.status === 'Active');
  const multi = active.filter((d) => d.currentVersion > 1).sort((a, b) => b.currentVersion - a.currentVersion);
  const rest = active.filter((d) => d.currentVersion <= 1);
  const picked = [...multi.slice(0, 10), ...rest].slice(0, perSite);

  writeFileSync(`${outDir}/${site}.ndjson`, picked.map((d) => JSON.stringify(d)).join('\n') + '\n');
  const row = {
    site,
    available: active.length,
    exported: picked.length,
    multiVersion: picked.filter((d) => d.currentVersion > 1).length,
    maxVersion: Math.max(0, ...picked.map((d) => d.currentVersion)),
  };
  summary.push(row);
  console.log(`${site}: exported ${row.exported} of ${row.available} (${row.multiVersion} with several versions, max v${row.maxVersion})`);
}

const md = [
  '# Sample data',
  '',
  'Cleaned documents exported with `node scripts/export-sample.mjs` (`GET /api/v1/export/documents?site=<key>`).',
  'One JSON object per line: `id`, `site`, `url`, `status`, `currentVersion` and `versions[]`, each version with its',
  'content hash, fields, structured blocks (headings, paragraphs, lists, tables) and links.',
  '',
  '| Site | Documents | With several versions | Highest version |',
  '|---|---:|---:|---:|',
  ...summary.map((r) => `| ${r.site} | ${r.exported} | ${r.multiVersion} | v${r.maxVersion} |`),
  '',
  'The `bookhaven-*` files come from the project\'s own local test site. The other three are public job postings crawled',
  'politely for this academic project; they stay the property of their publishers and are included only as a sample.',
  '',
].join('\n');
writeFileSync(`${outDir}/README.md`, md);
