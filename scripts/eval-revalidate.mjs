// Re-checks eval/questions.json against the CURRENT chunks in the database after a fresh crawl.
//   node scripts/eval-revalidate.mjs            -> prints a table, writes eval/revalidate.json
// For each answerable question: do all source pages still have current chunks, and do the key tokens of the
// expected answer (numbers, capitalised names, quoted job titles) still appear in those chunks' text?
// It reads through `docker compose exec postgres psql` (the database login stays inside the container).
import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync } from 'node:fs';

const FRESH_SINCE = process.env.FRESH_SINCE ?? new Date().toISOString().slice(0, 10); // pages must have been fetched on or after this date
const questions = JSON.parse(readFileSync(new URL('../eval/questions.json', import.meta.url), 'utf8'));

function psql(sql) {
  return execFileSync('docker', ['compose', 'exec', '-T', 'postgres', 'sh', '-c',
    'psql -U "$POSTGRES_USER" -d "${POSTGRES_DB:-$POSTGRES_USER}" -At -F "\t" -c "$0"', sql], { encoding: 'utf8', maxBuffer: 256 * 1024 * 1024 });
}

const esc = (s) => s.replace(/'/g, "''");
const norm = (s) => s.toLowerCase().replace(/\s+/g, ' ');

/** Tokens that must still be present for the expected answer to be true. */
function tokensOf(expectedRaw) {
  const expected = expectedRaw.replace(/We Work Remotely|Arbeitnow/g, ' '); // site names are not facts of a page
  const out = new Set();
  for (const m of expected.matchAll(/\d[\d.,]*/g)) out.add(m[0].replace(/[.,]+$/, ''));
  for (const m of expected.matchAll(/\b[A-Z][\w&'-]*(?:\s+[A-Z(][\w&'()/-]*)*/g)) {
    const t = m[0].trim();
    if (t.length > 2 && !['The', 'Yes', 'No', 'Both', 'Besides', 'Which', 'Compare'].includes(t)) out.add(t);
  }
  return [...out];
}

const report = [];
for (const q of questions) {
  if (q.category === 'unanswerable') { report.push({ id: q.id, category: q.category, verdict: 'unanswerable (check by hand)' }); continue; }
  const urls = q.source_urls ?? [];
  const found = {};
  let text = '';
  for (const u of urls) {
    const rows = psql(`select c.heading_path || E'\\n' || c.text from page_chunks c join pages p on p.id = c.page_id where c.is_current and c.source_url = '${esc(u)}' and p.last_seen_at >= date '${FRESH_SINCE}' order by c.chunk_index`).trim();
    found[u] = rows.length > 0;
    text += `\n${rows}`;
  }
  const hay = norm(text);
  const toks = tokensOf(q.expected_answer);
  const missing = toks.filter((t) => !hay.includes(norm(t)));
  const allSources = urls.length > 0 && Object.values(found).every(Boolean);
  const verdict = !allSources ? 'invalid: source page missing or not re-fetched' : missing.length === 0 ? 'valid' : `check: missing ${missing.join(' | ')}`;
  report.push({ id: q.id, category: q.category, verdict, sources: `${Object.values(found).filter(Boolean).length}/${urls.length}`, missing });
}
writeFileSync(new URL('../eval/revalidate.json', import.meta.url), JSON.stringify(report, null, 2));
for (const r of report) console.log(`${r.id} ${r.category.padEnd(12)} ${(r.sources ?? '').padEnd(4)} ${r.verdict}`);
const c = (p) => report.filter((r) => r.verdict.startsWith(p)).length;
console.log(`\nvalid ${c('valid')}, check ${c('check')}, invalid ${c('invalid')}, unanswerable ${c('unanswerable')}`);
