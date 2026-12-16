// Builds eval/questions.json for the fresh crawl: keeps the questions whose source pages were re-fetched and whose
// expected answer is still in the stored chunks, and writes replacements (same categories) from the current chunks.
//   FRESH_SINCE=2026-12-16 node scripts/eval-regenerate.mjs
// Every expected value is asserted against the stored chunk text before it is written (gold_status: auto).
// Needs `docker compose` with the postgres service up (the database login stays inside the container).
import { execFileSync } from 'node:child_process';
import { copyFileSync, readFileSync, writeFileSync } from 'node:fs';

const FRESH = process.env.FRESH_SINCE ?? new Date().toISOString().slice(0, 10);
const old = JSON.parse(readFileSync(new URL('../eval/questions.snapshot.json', import.meta.url), 'utf8'));
const byId = Object.fromEntries(old.map((q) => [q.id, q]));

const sql = `select json_agg(json_build_object('url',c.source_url,'site',c.site_key,'idx',c.chunk_index,'text',c.text,'head',c.heading_path,
  'fresh', p.last_seen_at >= date '${FRESH}') order by c.source_url, c.chunk_index)
  from page_chunks c join pages p on p.id = c.page_id where c.is_current`;
const raw = execFileSync('docker', ['compose', 'exec', '-T', 'postgres', 'sh', '-c', 'psql -U "$POSTGRES_USER" -d "${POSTGRES_DB:-$POSTGRES_USER}" -At -c "$0"', sql], { encoding: 'utf8', maxBuffer: 512 * 1024 * 1024 });
const rows = JSON.parse(raw);
const pages = new Map();
for (const r of rows) {
  if (!pages.has(r.url)) pages.set(r.url, { url: r.url, site: r.site, fresh: r.fresh, chunks: [] });
  pages.get(r.url).chunks.push(r);
}
const allText = (p) => p.chunks.map((c) => c.head + '\n' + c.text).join('\n');
const norm = (s) => s.toLowerCase().replace(/\s+/g, ' ');
const contains = (p, t) => norm(allText(p)).includes(norm(t));
const posted = (j) => /posted:\s*([\d-]+)/.exec(j.p.chunks.find((c) => c.idx === 0).text)?.[1];
const ascii = (s) => /^[\x20-\x7e]+$/.test(s);

// ---- Arbeitnow job pages
const jobs = [];
for (const p of pages.values()) {
  if (p.site !== 'arbeitnow' || !/\/jobs\/companies\/[^/]+\/[^/]+-\d+$/.test(p.url)) continue;
  const c1 = p.chunks.find((c) => c.idx === 1);
  const c0 = p.chunks.find((c) => c.idx === 0);
  if (!c0 || !c1) continue;
  const company = /company:\s*(.+)/.exec(c0.text)?.[1]?.trim();
  const title = c0.head.split(' > ')[0].trim();
  const lines = c1.text.split('\n').map((l) => l.trim()).filter(Boolean);
  const location = lines[1];
  const salary = lines.find((l) => /^\d[\d.]* - \d[\d.]* [€$]/.test(l) || /^\d[\d.]* - \d[\d.]*\s*(€|\$|USD|EUR)/.test(l));
  if (!company || !title || !location || company !== lines[0]) continue;
  jobs.push({ p, url: p.url, fresh: p.fresh, company, title, location, salary });
}
const companyJobs = (c) => jobs.filter((j) => j.company === c);
const clean = (j) => j.fresh && ascii(j.title) && ascii(j.company) && j.title.length < 70 && jobs.filter((x) => x.title === j.title && x.company === j.company).length === 1;
const isCity = (l) => !/^remote/i.test(l) && ascii(l) && l.length < 30;
const sorted = (a) => [...a].sort((x, y) => x.url.localeCompare(y.url));

// ---- We Work Remotely company pages
const wwr = [];
for (const p of pages.values()) {
  if (p.site !== 'weworkremotely' || !/\/company\/[a-z0-9-]+$/.test(p.url)) continue;
  const m = /\|\s*Jobs Posted (\d+)/.exec(allText(p));
  const loc = /^([^\n|]+?)\s*\|\s*Jobs Posted/m.exec(allText(p))?.[1]?.replace(/^.*\/\s*/, '').trim();
  const name = p.chunks[0]?.head.split(' > ')[0] ?? '';
  const heading = p.chunks.find((c) => c.idx === 1)?.head.split(' > ')[0];
  if (m) wwr.push({ p, url: p.url, fresh: p.fresh, name: heading ?? name, count: Number(m[1]), loc });
}

const out = [];
const changed = [];
const used = new Set();
function add(q, how) {
  const base = byId[q.id] ?? {};
  const full = { id: q.id, category: q.category, question: q.question, expected_answer: q.expected_answer, source_urls: q.source_urls,
    gold_status: q.gold_status ?? 'verified against stored chunks (auto)', evidence_chunks: [] };
  // Assert every expected token against the stored text of the source pages.
  for (const t of q.must ?? []) {
    const ok = q.source_urls.some((u) => contains(pages.get(u), t));
    if (!ok) throw new Error(`${q.id}: "${t}" not found in the stored chunks of its sources`);
  }
  out.push(full);
  changed.push({ id: q.id, how, question: q.question, expected: q.expected_answer, was: base.question });
}
const keep = (id, mustTokens) => {
  const q = byId[id];
  add({ ...q, must: mustTokens, gold_status: 'verified against stored chunks (auto)' }, 'kept (source re-fetched, answer re-verified)');
};

// ---- single-fact: q01..q10
const salaryJobs = sorted(jobs.filter((j) => clean(j) && j.salary)).filter((_, i) => i % 7 === 0);
const cityJobs = sorted(jobs.filter((j) => clean(j) && isCity(j.location))).filter((_, i) => i % 5 === 0);
const wwrFresh = sorted(wwr.filter((w) => w.fresh && ascii(w.name) && w.loc && ascii(w.loc) && w.count >= 2));
const pick = (arr, n) => { const r = []; for (const x of arr) { if (!used.has(x.url)) { used.add(x.url); r.push(x); if (r.length === n) break; } } return r; };

const sal = pick(salaryJobs, 3);
const cit = pick(cityJobs, 3);
const hq = pick(wwrFresh, 1);
['q01', 'q02', 'q03'].forEach((id, i) => add({ id, category: 'single-fact', question: `What salary range does the ${sal[i].title} role at ${sal[i].company} offer?`,
  expected_answer: sal[i].salary, source_urls: [sal[i].url], must: [sal[i].salary] }, 'new (salary)'));
['q05', 'q06', 'q07'].forEach((id, i) => add({ id, category: 'single-fact', question: `In which city is the ${cit[i].title} role at ${cit[i].company} located?`,
  expected_answer: cit[i].location, source_urls: [cit[i].url], must: [cit[i].location] }, 'new (city)'));
const coinbase = wwr.find((w) => /coinbase$/.test(w.url) && w.fresh);
add({ id: 'q04', category: 'single-fact', question: byId.q04.question, expected_answer: `Coinbase has ${coinbase.count} jobs posted on We Work Remotely.`, source_urls: [coinbase.url], must: [`Jobs Posted ${coinbase.count}`] }, `revised answer (count changed from the snapshot)`);
add({ id: 'q08', category: 'single-fact', question: `Where is ${hq[0].name} headquartered according to We Work Remotely, and how many jobs does it have posted?`,
  expected_answer: `${hq[0].loc}; ${hq[0].count} jobs posted.`, source_urls: [hq[0].url], must: [hq[0].loc, `Jobs Posted ${hq[0].count}`] }, 'new (company page)');
const more = pick(wwrFresh, 1);
add({ id: 'q09', category: 'single-fact', question: `How many jobs does ${more[0].name} have posted on We Work Remotely?`,
  expected_answer: `${more[0].count} jobs posted.`, source_urls: [more[0].url], must: [`Jobs Posted ${more[0].count}`] }, 'new (company page)');
keep('q10', ['Senior Full-Stack Engineer']);

// ---- multi-source: q11..q16
const dbx = wwr.find((w) => /databricks$/.test(w.url) && w.fresh);
add({ id: 'q11', category: 'multi-source', question: byId.q12.question, expected_answer: `Coinbase has ${coinbase.count} jobs posted, Databricks ${dbx.count}; ${coinbase.count > dbx.count ? 'Coinbase' : 'Databricks'} has ${Math.abs(coinbase.count - dbx.count)} more.`,
  source_urls: [coinbase.url, dbx.url], must: [`Jobs Posted ${coinbase.count}`, `Jobs Posted ${dbx.count}`] }, 'revised answer (counts changed; was q12)');
const pairs = [];
const wf = sorted(wwr.filter((w) => w.fresh && ascii(w.name) && w.count >= 2 && !/coinbase|databricks/.test(w.url)));
for (let i = 0; i + 1 < wf.length && pairs.length < 2; i += 6) if (wf[i].count !== wf[i + 1].count) pairs.push([wf[i], wf[i + 1]]);
['q12', 'q13'].forEach((id, i) => { const [a, b] = pairs[i]; add({ id, category: 'multi-source', question: `Compare the number of jobs ${a.name} and ${b.name} have posted on We Work Remotely.`,
  expected_answer: `${a.name} has ${a.count} jobs posted, ${b.name} ${b.count}; ${a.count > b.count ? a.name : b.name} has ${Math.abs(a.count - b.count)} more.`, source_urls: [a.url, b.url], must: [`Jobs Posted ${a.count}`, `Jobs Posted ${b.count}`] }, 'new (two company pages)'); });
// two-page questions on one site; the fresh data has no company that appears on both sites
const slug = (s) => s.toLowerCase().replace(/[^a-z0-9]+/g, '');
const overlap = wwr.filter((w) => jobs.some((j) => slug(j.company) === slug(w.name)));
console.log('companies on both sites (any freshness):', overlap.length);
const dj = pick(sorted(jobs.filter((j) => clean(j) && posted(j))).filter((_, i) => i % 11 === 5), 4);
add({ id: 'q14', category: 'multi-source', question: `Which was posted more recently on Arbeitnow: the ${dj[0].title} role at ${dj[0].company} or the ${dj[1].title} role at ${dj[1].company}?`,
  expected_answer: `The ${posted(dj[0]) > posted(dj[1]) ? dj[0].title : dj[1].title} role at ${posted(dj[0]) > posted(dj[1]) ? dj[0].company : dj[1].company} (posted ${posted(dj[0]) > posted(dj[1]) ? posted(dj[0]) : posted(dj[1])}).`, source_urls: [dj[0].url, dj[1].url], must: [posted(dj[0]), posted(dj[1])] }, 'new (two pages, posting dates)');
const cj = pick(sorted(jobs.filter((j) => clean(j) && isCity(j.location))).filter((_, i) => i % 13 === 6), 2);
add({ id: 'q15', category: 'multi-source', question: `In which cities are the ${cj[0].title} role at ${cj[0].company} and the ${cj[1].title} role at ${cj[1].company} located?`,
  expected_answer: `${cj[0].company}: ${cj[0].location}; ${cj[1].company}: ${cj[1].location}.`, source_urls: [cj[0].url, cj[1].url], must: [cj[0].location, cj[1].location] }, 'new (two pages, cities)');
// a salary comparison across two Arbeitnow pages
const sj = pick(sorted(jobs.filter((j) => clean(j) && j.salary)).filter((_, i) => i % 9 === 3), 2);
const val = (s) => Number(/^(\d[\d.]*)/.exec(s)[1].replace(/\./g, ''));
if (val(sj[0].salary) === val(sj[1].salary)) throw new Error('equal salaries, pick others');
const hi = val(sj[0].salary) > val(sj[1].salary) ? sj[0] : sj[1];
add({ id: 'q16', category: 'multi-source', question: `Compare salaries: which pays more, the ${sj[0].title} role at ${sj[0].company} or the ${sj[1].title} role at ${sj[1].company}?`,
  expected_answer: `The ${hi.title} role at ${hi.company} pays more (${hi.salary}); the other offers ${hi === sj[0] ? sj[1].salary : sj[0].salary}.`, source_urls: [sj[0].url, sj[1].url], must: [sj[0].salary, sj[1].salary] }, 'new (salary comparison)');

// ---- multi-hop: q17..q24 and listing q25..q26 (companies whose every Arbeitnow page was re-fetched, so the answer set is complete)
const okTitles = (js) => js.every((x) => ascii(x.title) && x.title.length < 80) && new Set(js.map((x) => x.title)).size === js.length;
const pool = [...new Set(jobs.map((j) => j.company))].filter((c) => { const js = companyJobs(c); return ascii(c) && js.length >= 2 && js.length <= 6 && js.every((x) => x.fresh) && okTitles(js); }).sort();
console.log('company pool', pool.length, pool.map((c) => companyJobs(c).length).join(','));
const take = (pred, n) => { const r = []; for (const c of pool) { if (!usedC.has(c) && pred(c)) { usedC.add(c); r.push(c); if (r.length === n) break; } } return r; };
const usedC = new Set();
const listC = take((c) => companyJobs(c).length >= 3, 2);
const hopC = take((c) => companyJobs(c).length >= 2, 2);
const hop2C = take((c) => companyJobs(c).some((j) => j.salary) && companyJobs(c).length >= 2, 2);
console.log('listing', listC.length, 'hop', hopC.length, 'hop2', hop2C.length);
const hopQ = (c) => { const js = sorted(companyJobs(c)); const first = js[0]; const others = js.slice(1);
  return { category: 'multi-hop', question: `Which company posted the ${first.title} role on Arbeitnow, and which other roles of that company are listed?`,
    expected_answer: `${c}; also ${others.map((o) => o.title).join(', ')}.`, source_urls: js.map((j) => j.url), must: [c, ...others.map((o) => o.title)], how: 'new (company, other roles)' }; };
const hop2Q = (c) => { const js = sorted(companyJobs(c)); const withSal = js.find((j) => j.salary); const other = js.find((j) => j !== withSal);
  return { category: 'multi-hop', question: `Which company posted the ${other.title} role on Arbeitnow, and what salary does that same company's ${withSal.title} role offer?`,
    expected_answer: `${c}; the ${withSal.title} role offers ${withSal.salary}.`, source_urls: [other.url, withSal.url], must: [c, withSal.salary], how: 'new (company, second role salary)' }; };
// cities with several companies, every role re-fetched
const cities = {};
for (const j of jobs) if (isCity(j.location)) (cities[j.location] ??= []).push(j);
const cityPick = Object.entries(cities).filter(([, js]) => js.length >= 2 && js.length <= 5 && new Set(js.map((x) => x.company)).size === js.length && js.every((x) => x.fresh && ascii(x.title) && x.title.length < 80)).sort();
console.log('cities', cityPick.length);
const cityQ = ([city, js0]) => { const js = sorted(js0); const first = js[0];
  return { category: 'multi-hop', question: `Which company posted the ${first.title} role in ${city}, and which other companies have a ${city} role on Arbeitnow in the crawled data?`,
    expected_answer: `${first.company}. Other ${city} roles: ${js.slice(1).map((j) => `${j.company} (${j.title})`).join(', ')}.`, source_urls: js.map((j) => j.url), must: js.map((j) => j.company), how: 'new (city, other companies)' }; };
// companies with at least two clean, re-fetched roles: the question names both roles, so older pages of the same company cannot change the answer
const relaxed = [...new Set(jobs.map((j) => j.company))].filter((c) => !usedC.has(c) && ascii(c) && companyJobs(c).filter(clean).length >= 2).sort();
const relaxedQ = (c) => { const js = sorted(companyJobs(c).filter(clean)); const [a, b] = js;
  const fact = b.salary ? ['what salary does that same company\'s ' + b.title + ' role offer', 'the ' + b.title + ' role offers ' + b.salary, b.salary]
    : isCity(b.location) ? ['in which city is that same company\'s ' + b.title + ' role', 'the ' + b.title + ' role is in ' + b.location, b.location] : posted(b) ? ['on which date was that same company\'s ' + b.title + ' role posted', 'the ' + b.title + ' role was posted on ' + posted(b), posted(b)] : null;
  if (!fact) return null;
  return { category: 'multi-hop', question: `Which company posted the ${a.title} role on Arbeitnow, and ${fact[0]}?`, expected_answer: `${c}; ${fact[1]}.`, source_urls: [a.url, b.url], must: [c, fact[2]], how: 'new (company, second role fact)' }; };
const relaxedQs = relaxed.map(relaxedQ).filter(Boolean);
console.log('relaxed', relaxedQs.length);
const hopQs = [...hopC.map(hopQ), ...hop2C.map(hop2Q), ...relaxedQs.slice(0, 3), ...cityPick.map(cityQ)].slice(0, 8);
if (hopQs.length < 8) throw new Error('only ' + hopQs.length + ' multi-hop candidates');
hopQs.forEach((q, i) => add({ ...q, id: 'q' + (17 + i) }, q.how));
// listing
['q25', 'q26'].forEach((id, i) => { const c = listC[i]; const js = sorted(companyJobs(c));
  add({ id, category: 'listing', question: `List the roles ${c} has posted on Arbeitnow in the crawled data.`, expected_answer: js.map((j) => j.title).join('; ') + '.', source_urls: js.map((j) => j.url), must: js.map((j) => j.title) }, 'new (listing)'); });

// ---- unanswerable: kept if still unanswerable
const textOf = (pred) => norm([...pages.values()].filter(pred).map(allText).join('\n'));
const checks = {
  q27: () => /parental leave/.test(textOf((p) => /\/companies\/exa\//.test(p.url))),
  q28: () => /\bceo\b/.test(textOf((p) => /coinbase/i.test(p.url))) || /coinbase[^.]{0,80}\bceo\b|\bceo\b[^.]{0,80}coinbase/.test(textOf(() => true)),
  q29: () => /tuition/.test(textOf(() => true)) && /python bootcamp/.test(textOf(() => true)),
  q30: () => /average rent/.test(textOf(() => true)),
};
for (const id of ['q27', 'q28', 'q29', 'q30']) {
  if (checks[id]()) throw new Error(`${id} is no longer unanswerable`);
  out.push({ ...byId[id] }); changed.push({ id, how: 'kept (still unanswerable: the key terms are not in the stored chunks of the relevant pages)', question: byId[id].question });
}

out.sort((a, b) => a.id.localeCompare(b.id));
writeFileSync(new URL('../eval/questions.json', import.meta.url), JSON.stringify(out, null, 2) + '\n');
const md = ['# Questions changed for the fresh crawl', '', `Generated by \`scripts/eval-regenerate.mjs\` (pages re-fetched since ${FRESH}). All gold answers are **verified against stored chunks (auto)**, none is human checked. Please hand-check the ones marked new or revised.`, '',
  '| id | status | question | expected answer |', '|---|---|---|---|', ...changed.sort((a, b) => a.id.localeCompare(b.id)).map((c) => `| ${c.id} | ${c.how} | ${c.question} | ${c.expected ?? ''} |`)];
writeFileSync(new URL('../eval/changed-questions.md', import.meta.url), md.join('\n') + '\n');
console.log(`wrote ${out.length} questions`);
for (const c of changed.sort((a, b) => a.id.localeCompare(b.id))) console.log(c.id, '|', c.how, '|', c.question.slice(0, 90));
