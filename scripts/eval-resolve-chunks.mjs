import './load-env.mjs';
// Adds chunk ids to the gold evidence of eval/questions.json once the pages are indexed:  node scripts/eval-resolve-chunks.mjs
// For every source URL it asks GET /api/v1/chunks?url= and stores the page's current chunks as `evidence_chunks`
// ({url, chunkId, headingPath, preview}). Which chunk actually holds the answer is a human decision, so the gold status stays
// "needs human check" and unresolved URLs (page not indexed yet) are listed. Credentials come from the environment, never .env.
import { readFileSync, writeFileSync } from 'node:fs';

const base = process.env.API_URL ?? 'http://localhost:8080';
const email = process.env.EVAL_EMAIL ?? process.env.SEED_ADMIN_EMAIL;
const password = process.env.EVAL_PASSWORD ?? process.env.SEED_ADMIN_PASSWORD;
if (!email || !password) { console.error('Set EVAL_EMAIL and EVAL_PASSWORD in the environment.'); process.exit(2); }
const login = await fetch(`${base}/api/v1/auth/login`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email, password }) }).then((r) => r.json());
const token = (login.payload ?? login).accessToken;
if (!token) { console.error('Login failed.'); process.exit(2); }

const file = new URL('../eval/questions.json', import.meta.url);
const questions = JSON.parse(readFileSync(file, 'utf8'));
const missing = [];
for (const q of questions) {
  q.evidence_chunks = [];
  for (const url of q.source_urls) {
    const res = await fetch(`${base}/api/v1/chunks?url=${encodeURIComponent(url)}`, { headers: { Authorization: `Bearer ${token}` } }).then((r) => r.json());
    const chunks = res.payload ?? [];
    if (chunks.length === 0) missing.push(`${q.id} ${url}`);
    for (const c of chunks) q.evidence_chunks.push({ url, chunkId: c.chunkId, headingPath: c.headingPath, preview: c.preview });
  }
}
writeFileSync(file, JSON.stringify(questions, null, 2) + '\n');
console.log(`Resolved chunk ids for ${questions.length} questions.`);
if (missing.length) console.log(`No indexed chunks for ${missing.length} source URL(s):\n  ${missing.join('\n  ')}`);
