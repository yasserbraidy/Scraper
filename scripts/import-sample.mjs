// Loads the Phase 1 sample export into the running compose database, so the pages the evaluation questions were written
// against exist without crawling:
//
//   node scripts/import-sample.mjs [--sites weworkremotely,arbeitnow,remoteok] [--pilot N] [--dry-run]
//
//   --pilot N   import only N indexable documents (round-robin over the sites), to try the AI pipeline on a few pages first
//   --dry-run   print what would be imported and change nothing
//
// Reads docs/sample-data/<site>.ndjson. One SQL transaction; every insert is ON CONFLICT DO NOTHING, so a re-run adds nothing
// and no existing row (for example the bookhaven-* and chaos-lab pages) is modified or deleted. Page and version timestamps come
// from the export, so pages are older than the reconciler's 5-minute threshold and are picked up by the AI pipeline. The export has
// no links, so page_links stays empty. The database credentials are read inside the postgres container, never by this script.
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { buildSql, isIndexable, pilot, toRows } from './import-sample-lib.mjs';

const args = process.argv.slice(2);
const opt = (name, fallback) => { const i = args.indexOf(`--${name}`); return i < 0 ? fallback : (args[i + 1] ?? true); };
const sites = String(opt('sites', 'weworkremotely,arbeitnow,remoteok')).split(',');
const pilotN = Number(opt('pilot', 0));
const dryRun = args.includes('--dry-run');

const catalog = JSON.parse(readFileSync(new URL('../config/sites.json', import.meta.url), 'utf8'));
const patterns = Object.fromEntries((catalog.sites ?? catalog).map((s) => [s.key, s.aiIndexPatterns ?? []]));

const bySite = {};
for (const site of sites) {
  const file = new URL(`../docs/sample-data/${site}.ndjson`, import.meta.url);
  bySite[site] = readFileSync(file, 'utf8').split('\n').filter(Boolean).map((l) => JSON.parse(l));
}

const docs = pilotN > 0 ? pilot(bySite, patterns, pilotN) : Object.values(bySite).flat();
const pages = [];
const versions = [];
for (const doc of docs) {
  const r = toRows(doc);
  pages.push(r.page);
  versions.push(...r.versions);
}

const count = (site) => ({ pages: pages.filter((p) => p.site === site).length, versions: versions.filter((v) => pages.find((p) => p.id === v.page_id)?.site === site).length });
console.log(`Importing ${pages.length} pages and ${versions.length} versions:`);
for (const site of sites) console.log(`  ${site}: ${JSON.stringify(count(site))}, indexable ${pages.filter((p) => p.site === site && isIndexable(p.url, patterns[site])).length}`);
if (dryRun) {
  console.log('Dry run: nothing changed.');
  process.exit(0);
}

const psql = (sql) => execFileSync('docker', ['compose', 'exec', '-T', 'postgres', 'sh', '-c', 'psql -v ON_ERROR_STOP=1 -At -U "$POSTGRES_USER" "$POSTGRES_DB"'], { input: sql, encoding: 'utf8', maxBuffer: 1 << 28 });
const before = psql('SELECT count(*) FROM pages; SELECT count(*) FROM page_versions;').trim().split('\n');
psql(buildSql(pages, versions));
const after = psql('SELECT count(*) FROM pages; SELECT count(*) FROM page_versions;').trim().split('\n');
console.log(`pages ${before[0]} -> ${after[0]}, page_versions ${before[1]} -> ${after[1]}`);
