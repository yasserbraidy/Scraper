import './load-env.mjs';
// Cost report from the ledger:  node scripts/cost-report.mjs [--days 365]   ->  report/cost.md
// Credentials come from the environment only (EVAL_EMAIL/EVAL_PASSWORD); this script never reads .env or any key file.
import { mkdirSync, writeFileSync } from 'node:fs';
import { costMarkdown } from './cost-format.mjs';

const i = process.argv.indexOf('--days');
const days = i < 0 ? 365 : Number(process.argv[i + 1]);
const base = process.env.API_URL ?? 'http://localhost:8080';
const email = process.env.EVAL_EMAIL ?? process.env.SEED_ADMIN_EMAIL;
const password = process.env.EVAL_PASSWORD ?? process.env.SEED_ADMIN_PASSWORD;
if (!email || !password) { console.error('Set EVAL_EMAIL and EVAL_PASSWORD in the environment.'); process.exit(2); }
const login = await fetch(`${base}/api/v1/auth/login`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email, password }) }).then((r) => r.json());
const token = (login.payload ?? login).accessToken;
if (!token) { console.error('Login failed.'); process.exit(2); }
const res = await fetch(`${base}/api/v1/ai/usage?days=${days}`, { headers: { Authorization: `Bearer ${token}` } }).then((r) => r.json());
if (!res.payload) { console.error(res.message ?? 'No usage report.'); process.exit(1); }

const md = costMarkdown(res.payload, days, { Index: 'EmbedChunks, graph node embeddings', Extract: 'ExtractGraph', Ask: '/ask answers and re-ranking', Eval: 'evaluation runs', Judge: 'judge, groundedness, entity-merge check' });
mkdirSync(new URL('../report/', import.meta.url), { recursive: true });
writeFileSync(new URL('../report/cost.md', import.meta.url), md);
console.log(md);
