// Exports a random sample of entity-resolution merges for the hand check:  node scripts/export-merges.mjs [20]
// Credentials come from the environment (EVAL_EMAIL/EVAL_PASSWORD or SEED_ADMIN_EMAIL/SEED_ADMIN_PASSWORD); .env is never read.
import { writeFileSync } from 'node:fs';
const take = Number(process.argv[2] ?? 20);
const base = process.env.API_URL ?? 'http://localhost:8080';
const email = process.env.EVAL_EMAIL ?? process.env.SEED_ADMIN_EMAIL;
const password = process.env.EVAL_PASSWORD ?? process.env.SEED_ADMIN_PASSWORD;
if (!email || !password) { console.error('Set EVAL_EMAIL and EVAL_PASSWORD in the environment.'); process.exit(2); }
const login = await fetch(`${base}/api/v1/auth/login`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email, password }) }).then((r) => r.json());
const token = (login.payload ?? login).accessToken;
const res = await fetch(`${base}/api/v1/graph/merges?take=${take}`, { headers: { Authorization: `Bearer ${token}` } }).then((r) => r.json());
const rows = res.payload ?? [];
const md = ['# Entity merge hand check', '', `${rows.length} merges sampled at random. Mark each as correct or wrong.`, '',
  '| # | Type | Kept node | Merged spelling | Rule | Correct? |', '|---|---|---|---|---|---|',
  ...rows.map((m, i) => `| ${i + 1} | ${m.type} | ${m.node} | ${m.merged} | ${m.rule} | [ ] yes  [ ] no |`)];
writeFileSync(new URL('../graph/merge-check.md', import.meta.url), md.join('\n') + '\n');
console.log(`Wrote graph/merge-check.md (${rows.length} merges)`);
