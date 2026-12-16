// Writes eval/merge-check.md: 20 entity merges drawn with a fixed seed (MERGE_SEED, default 20261216) from kg_merge_log, excluding Job
// nodes whose names carry listing-card text. Each row has both names, the rule, one source snippet per name (an evidence span if one
// contains the name, else the text of an evidence chunk, else the first evidence chunk of the node, labelled) and an empty Human box.
// Reads the database through the compose postgres container (credentials stay there).
import { execFileSync } from 'node:child_process';
import { writeFileSync } from 'node:fs';

const seed = Number(process.env.MERGE_SEED ?? 20261216);
let s = seed >>> 0;
const rnd = () => { s = (s + 0x6D2B79F5) >>> 0; let t = s; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
const sql = (q) => execFileSync('docker', ['compose', 'exec', '-T', 'postgres', 'sh', '-c',
  'psql -U "$POSTGRES_USER" -d "${POSTGRES_DB:-$POSTGRES_USER}" -At -c "$0"', q], { encoding: 'utf8', maxBuffer: 1 << 27 }).trim();
const lit = (v) => `'${String(v).replace(/'/g, "''")}'`;

// Everything needed in two queries: eligible merges, and the evidence rows (span, chunk text) of their nodes.
const merges = JSON.parse(sql(`select coalesce(json_agg(t order by t.id),'[]') from (
  select m.id, m.node_id, m.merged_name, m.rule, n.name as kept, n.type from kg_merge_log m join kg_node n on n.id = m.node_id
  where not (n.type = 'Job' and (n.name ~ E'\\\\m[0-9]+[dw]\\\\M' or n.name like '%HQ:%' or m.merged_name like '%HQ:%' or n.name ~ '(New|Featured|Boosted)')) 
    and exists (select 1 from kg_edge g join kg_evidence e on e.edge_id = g.id where g.source_id = n.id or g.target_id = n.id)) t`));
const all = sql("select count(*) from kg_merge_log");
const jobsExcluded = Number(all) - merges.length;
const byType = merges.reduce((a, m) => (a[m.type] = (a[m.type] ?? 0) + 1, a), {});
for (let i = merges.length - 1; i > 0; i--) { const j = Math.floor(rnd() * (i + 1)); [merges[i], merges[j]] = [merges[j], merges[i]]; }
const pick = merges.slice(0, 20);

const evidence = (nodeId) => JSON.parse(sql(`select coalesce(json_agg(x),'[]') from (select e.source_url as url, e.span, c.text from kg_evidence e join kg_edge g on g.id = e.edge_id
  left join page_chunks c on c.id = e.chunk_id where g.source_id = ${lit(nodeId)} or g.target_id = ${lit(nodeId)} limit 60) x`));
const clean = (v) => String(v ?? '').replace(/\s+/g, ' ').trim();
const around = (text, name) => { const t = clean(text); const i = t.toLowerCase().indexOf(name.toLowerCase()); const a = Math.max(0, i - 80); return (a ? '...' : '') + t.slice(a, a + 260) + (a + 260 < t.length ? '...' : ''); };
const snippet = (ev, name) => {
  const sp = ev.find((e) => e.span && e.span.toLowerCase().includes(name.toLowerCase()));
  if (sp) return `${sp.url} | span: "${clean(sp.span)}"`;
  const ch = ev.find((e) => e.text && e.text.toLowerCase().includes(name.toLowerCase()));
  if (ch) return `${ch.url} | chunk text: "${around(ch.text, name)}"`;
  const any = ev.find((e) => e.text);
  return any ? `(no stored evidence contains this exact name; first evidence chunk of the kept node) ${any.url} | chunk text: "${clean(any.text).slice(0, 260)}"` : '(unexpected: no evidence)';
};

const byRule = sql("select string_agg(rule || ' ' || c, ', ') from (select rule, count(*) c from kg_merge_log group by 1 order by 2 desc) x");
let md = `# Merge check: 20 entity merges (hand check)\n\nSeed: **${seed}** (\`MERGE_SEED=${seed} node scripts/merge-check.mjs\` rebuilds this selection from the same database).\n\n`
  + `Source: \`kg_merge_log\` (${all} merges in total: ${byRule}). Excluded: Job nodes whose names carry listing-card text and nodes without any stored evidence, ${jobsExcluded} merges. `
  + `Eligible: ${merges.length} merges (${Object.entries(byType).map(([k, v]) => `${k} ${v}`).join(', ')}); ${merges.length >= 20 ? '20 drawn with the seed' : `only ${merges.length} exist, so all of them are listed`}.\n\n`
  + `For each row: the kept node, the name merged into it, the rule, and one source snippet per name (evidence span if one contains the name, otherwise the text of an evidence chunk of the kept node).\n`
  + `Tick **Human**: correct = the two names are the same real-world entity; wrong = they are different entities.\n\n`;
console.log('seed', seed, 'eligible', merges.length, JSON.stringify(byType));
for (const [i, r] of pick.entries()) {
  const ev = evidence(r.node_id);
  md += `## ${i + 1}. ${r.type}: "${r.merged_name}" merged into "${r.kept}"\n\n- Rule: \`${r.rule}\`\n- Kept name snippet: ${snippet(ev, r.kept)}\n- Merged name snippet: ${snippet(ev, r.merged_name)}\n- Human: [ ] correct   [ ] wrong\n\n`;
}
writeFileSync('eval/merge-check.md', md);
console.log('wrote eval/merge-check.md', pick.length, 'rows');
