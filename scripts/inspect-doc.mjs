// Print the cleaned blocks and fields of the first document whose URL contains a substring:
//   node scripts/inspect-doc.mjs <site> <urlSubstring> [maxBlocks]
import { readFileSync } from 'node:fs';
try { for (const l of readFileSync(new URL('../.env', import.meta.url), 'utf8').split(/\r?\n/)) { const m = l.match(/^([A-Z_]+)=(.*)$/); if (m && !(m[1] in process.env)) process.env[m[1]] = m[2]; } } catch {}
const base = process.env.API_URL ?? 'http://localhost:8080';
const [site, part, max = '16'] = process.argv.slice(2);
const j = async (path, token, init) => { const r = await fetch(`${base}/api/v1${path}`, { ...init, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) } }); const b = await r.json(); return b.payload ?? b; };
const { accessToken: t } = await j('/auth/login', null, { method: 'POST', body: JSON.stringify({ email: process.env.SEED_ADMIN_EMAIL, password: process.env.SEED_ADMIN_PASSWORD }) });
const list = await j(`/documents?site=${site}&pageSize=100&q=${encodeURIComponent(part)}`, t);
const hit = list.items.find((i) => i.url.includes(part));
if (!hit) { console.log('no match among', list.items.length); process.exit(1); }
const d = await j(`/documents/${hit.id}`, t);
console.log(d.url, '| v' + d.version, '|', d.title, '\nfields:', JSON.stringify(hit.fields), '\nblocks:', d.blocks.length);
for (const b of d.blocks.slice(0, Number(max))) console.log(' ', b.type, b.level ?? '', (b.text ?? [...(b.items ?? []).slice(0, 2), ...(b.rows ?? []).slice(0, 2).map((r) => r.join(' | '))].join(' // ')).slice(0, 120));
