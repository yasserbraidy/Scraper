// Queues re-indexing of every current page version (POST /api/v1/ai/reindex):  node --env-file=.env scripts/reindex.mjs [site]
// Enqueue only; the workers do the chunking, embedding and extraction (cached content costs nothing). Credentials come from the
// environment (EVAL_EMAIL/EVAL_PASSWORD or SEED_ADMIN_EMAIL/SEED_ADMIN_PASSWORD); this script never prints them.
const base = process.env.API_URL ?? 'http://localhost:8080';
const email = process.env.EVAL_EMAIL ?? process.env.SEED_ADMIN_EMAIL;
const password = process.env.EVAL_PASSWORD ?? process.env.SEED_ADMIN_PASSWORD;
if (!email || !password) { console.error('Set EVAL_EMAIL and EVAL_PASSWORD (or SEED_ADMIN_EMAIL / SEED_ADMIN_PASSWORD) in the environment.'); process.exit(2); }
const login = await fetch(`${base}/api/v1/auth/login`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email, password }) }).then((r) => r.json());
const token = (login.payload ?? login).accessToken;
if (!token) { console.error('Login failed.'); process.exit(2); }
const site = process.argv[2] ? `?site=${encodeURIComponent(process.argv[2])}` : '';
const res = await fetch(`${base}/api/v1/ai/reindex${site}`, { method: 'POST', headers: { Authorization: `Bearer ${token}` } }).then((r) => r.json());
console.log(res.payload !== undefined ? `Queued ${res.payload} page versions.` : `Failed: ${res.message ?? 'unknown error'}`);
