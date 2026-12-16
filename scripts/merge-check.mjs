// Writes eval/merge-check.md: 20 random rows of kg_merge_log with both names, the rule and one source snippet per name,
// plus an empty Human box per row. Reads the database through the compose postgres container (credentials stay there).
import { execFileSync } from 'node:child_process';
import { writeFileSync } from 'node:fs';

const sql = (q) => execFileSync('docker', ['compose', 'exec', '-T', 'postgres', 'sh', '-c',
  'psql -U "$POSTGRES_USER" -d "${POSTGRES_DB:-$POSTGRES_USER}" -At -c "$0"', q], { encoding: 'utf8', maxBuffer: 1 << 26 }).trim();
const lit = (s) => `'${String(s).replace(/'/g, "''")}'`;

const rows = JSON.parse(sql(`select coalesce(json_agg(t),'[]') from (
  select m.id, m.merged_name, m.rule, n.name as kept, n.type from kg_merge_log m join kg_node n on n.id = m.node_id order by random() limit 20) t`));
const total = sql('select count(*) from kg_merge_log');
const byRule = sql("select string_agg(rule || ' ' || c, ', ') from (select rule, count(*) c from kg_merge_log group by 1 order by 2 desc) x");

const snippet = (nodeId, name) => {
  const r = sql(`select e.source_url || ' | ' || replace(replace(e.span, E'\\n', ' '), E'\\r', ' ') from kg_evidence e join kg_edge g on g.id = e.edge_id
    where (g.source_id = ${lit(nodeId)} or g.target_id = ${lit(nodeId)}) and e.span ilike ${lit('%' + name + '%')} limit 1`);
  if (r) return r;
  const c = sql(`select c.source_url || ' | ...' || replace(replace(substring(c.text from greatest(position(lower(${lit(name)}) in lower(c.text)) - 60, 1) for 220), E'\\n', ' '), E'\\r', ' ') || '...' from page_chunks c where c.id in (select e.chunk_id from kg_evidence e join kg_edge g on g.id = e.edge_id where g.source_id = ${lit(nodeId)} or g.target_id = ${lit(nodeId)}) and c.text ilike ${lit('%' + name + '%')} limit 1`);
  return c || '(no stored evidence span or evidence chunk contains this exact name)';
};

let md = `# Merge check: 20 random entity merges (hand check)\n\nSource: \`kg_merge_log\` of the database in \`db/dump.sql.gz\` (${total} merges: ${byRule}). 20 rows drawn at random, so the rules appear roughly in proportion; \`exact\` merges are the least risky.\nFor each row: the node that was kept, the name that was merged into it, the rule, and one stored evidence span that contains each name (from \`kg_evidence\`, on edges of the kept node).\nTick **Human** after reading: correct = the two names are the same real-world entity; wrong = they are different entities.\n\n`;
const ids = sql("select string_agg(id::text, ',') from kg_node where false");
for (const [i, r] of rows.entries()) {
  const nodeId = sql(`select node_id from kg_merge_log where id = ${lit(r.id)}`);
  md += `## ${i + 1}. ${r.type}: "${r.merged_name}" merged into "${r.kept}"\n\n- Rule: \`${r.rule}\`\n- Kept name snippet: ${snippet(nodeId, r.kept)}\n- Merged name snippet: ${snippet(nodeId, r.merged_name)}\n- Human: [ ] correct   [ ] wrong\n\n`;
}
void ids;
writeFileSync('eval/merge-check.md', md);
console.log('wrote eval/merge-check.md', rows.length, 'rows');
