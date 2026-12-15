// Read-only diagnosis of graph mode:  node --env-file=.env scripts/graph-diagnose.mjs [out.json]
// Asks every question of eval/questions.json in graph mode (answers already cached cost nothing) and records, per question, how the
// graph was entered and walked: retrieval path, depth and nodes reached, facts passed to the answer prompt, and the refusal reason.
// It changes nothing in the database. Credentials come from the environment only; it never prints them.
import { readFileSync, writeFileSync } from 'node:fs';

const base = process.env.API_URL ?? 'http://localhost:8080';
const email = process.env.EVAL_EMAIL ?? process.env.SEED_ADMIN_EMAIL;
const password = process.env.EVAL_PASSWORD ?? process.env.SEED_ADMIN_PASSWORD;
if (!email || !password) { console.error('Set EVAL_EMAIL and EVAL_PASSWORD (or SEED_ADMIN_EMAIL / SEED_ADMIN_PASSWORD).'); process.exit(2); }
const login = await fetch(`${base}/api/v1/auth/login`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email, password }) }).then((r) => r.json());
const token = (login.payload ?? login).accessToken;
if (!token) { console.error('Login failed.'); process.exit(2); }
const headers = { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` };

const questions = JSON.parse(readFileSync(new URL('../eval/questions.json', import.meta.url), 'utf8'));
const rows = [];
for (const q of questions) {
  const res = await fetch(`${base}/api/v1/ask`, { method: 'POST', headers, body: JSON.stringify({ question: q.question, mode: 'graph' }) }).then((r) => r.json());
  const a = res.payload;
  if (!a) { rows.push({ id: q.id, category: q.category, error: res.message }); continue; }
  const sub = a.subgraph;
  const seedIds = sub ? sub.seeds : [];
  const nodes = sub ? sub.nodes : [];
  const sourceUrls = new Set(q.source_urls);
  rows.push({
    id: q.id, category: q.category, question: q.question, retrieval: a.stats.retrieval, answered: a.answered,
    seeds: nodes.filter((n) => seedIds.includes(n.id)).map((n) => `${n.type}:${n.name}`),
    maxDepth: nodes.reduce((m, n) => Math.max(m, n.depth), 0), nodesReached: nodes.length, edges: sub ? sub.edges.length : 0,
    facts: a.sources.length, factsFromGoldPages: a.sources.filter((s) => sourceUrls.has(s.url)).length,
    goldPagesCovered: [...sourceUrls].filter((u) => a.sources.some((s) => s.url === u)).length, goldPages: sourceUrls.size,
    goldCompanyPages: q.source_urls.filter((u) => u.includes('/company/')).length,
    removedCitations: a.stats.removedCitations, removedClaims: a.stats.removedClaims, answer: a.answer.slice(0, 160),
  });
}
// --facts q10,q21 prints the numbered facts that went to the answer prompt for those questions (in prompt order).
const factsFor = (() => { const i = process.argv.indexOf('--facts'); return i < 0 ? [] : (process.argv[i + 1] ?? '').split(','); })();
for (const id of factsFor) {
  const q = questions.find((x) => x.id === id);
  const a = (await fetch(`${base}/api/v1/ask`, { method: 'POST', headers, body: JSON.stringify({ question: q.question, mode: 'graph' }) }).then((r) => r.json())).payload;
  console.log(`\n== ${id} ${q.question}\nanswer: ${a.answer.slice(0, 200)}`);
  a.sources.forEach((s) => console.log(`  ${s.id} depthScore=${s.score.toFixed(2)} ${s.headingPath.slice(0, 110)} <- ${s.url.slice(-38)}`));
}
const outArg = process.argv[2] && !process.argv[2].startsWith('--') ? process.argv[2] : 'graph-diagnosis.json';
writeFileSync(outArg, JSON.stringify(rows, null, 2));
for (const r of rows) {
  console.log(`${r.id} ${r.category.padEnd(13)} ${String(r.retrieval).padEnd(26)} ans=${r.answered} seeds=${(r.seeds ?? []).length} d=${r.maxDepth} nodes=${r.nodesReached} facts=${r.facts} goldCov=${r.goldPagesCovered}/${r.goldPages} company=${r.goldCompanyPages}`);
}
