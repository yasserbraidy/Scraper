// Tiny authenticated GET helper:  node scripts/api.mjs "/documents?site=weworkremotely&pageSize=5"
import { readFileSync } from 'node:fs';
try { for (const l of readFileSync(new URL('../.env', import.meta.url), 'utf8').split(/\r?\n/)) { const m = l.match(/^([A-Z_]+)=(.*)$/); if (m && !(m[1] in process.env)) process.env[m[1]] = m[2]; } } catch {}
const base = process.env.API_URL ?? 'http://localhost:8080';
const login = await fetch(`${base}/api/v1/auth/login`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email: process.env.SEED_ADMIN_EMAIL, password: process.env.SEED_ADMIN_PASSWORD }) }).then((r) => r.json());
const token = (login.payload ?? login).accessToken;
const res = await fetch(`${base}/api/v1${process.argv[2]}`, { headers: { Authorization: `Bearer ${token}` } });
console.error(res.status); console.log(await res.text());
