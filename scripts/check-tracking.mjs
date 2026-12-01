// Calls the tracking endpoints against a running stack:  node scripts/check-tracking.mjs [baseUrl] [email] [password]
const base = process.argv[2] ?? 'http://localhost:8080';
const email = process.argv[3] ?? process.env.SEED_ADMIN_EMAIL ?? 'admin@example.com';
const password = process.argv[4] ?? process.env.SEED_ADMIN_PASSWORD;
const call = async (path, init = {}, token) => {
  const res = await fetch(`${base}/api/v1${path}`, {
    ...init,
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
  });
  const body = await res.json();
  if (!res.ok) throw new Error(`${path} -> ${res.status} ${JSON.stringify(body)}`);
  return body.payload;
};
const { accessToken: t } = await call('/auth/login', { method: 'POST', body: JSON.stringify({ email, password }) });

const tp = await call('/metrics/throughput?minutes=30&bucketSeconds=60', {}, t);
console.log('throughput', { total: tp.totalFinished, ppm: tp.pagesPerMinute, buckets: tp.points.length, peak: Math.max(...tp.points.map((p) => p.succeeded)) });
const jobs = await call('/jobs?pageSize=3', {}, t);
console.log('jobs', jobs.totalCount, jobs.items[0]?.url, jobs.items[0]?.status);
const dead = await call('/jobs?status=Dead&pageSize=3', {}, t);
console.log('dead jobs', dead.totalCount);
const act = await call('/activity?take=8', {}, t);
console.log('activity', act.map((e) => `${e.type}:${e.title}`));
const changes = await call('/changes?kind=Changed&pageSize=3', {}, t);
console.log('changes', changes.totalCount, changes.items.map((c) => `${c.title} v${c.previousVersionNo}->v${c.versionNo}`));
const fresh = await call('/changes?kind=New&pageSize=1', {}, t);
console.log('new', fresh.totalCount);
if (changes.items[0]) {
  const d = await call(`/documents/${changes.items[0].documentId}/diff`, {}, t);
  console.log('diff', { from: d.fromVersion, to: d.toVersion, added: d.added, removed: d.removed, fields: d.fields });
}
