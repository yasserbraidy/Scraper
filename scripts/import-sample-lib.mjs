// Pure functions of the sample importer (no I/O): unit-tested in import-sample.test.mjs.
import { createHash } from 'node:crypto';

const sha256 = (text) => createHash('sha256').update(text, 'utf8').digest('hex');

/** A stable UUID for a page version: the export has no version ids, so they are derived from the document id and version number. */
export function versionId(documentId, versionNo) {
  const h = sha256(`page-version:${documentId}:${versionNo}`);
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-5${h.slice(13, 16)}-a${h.slice(17, 20)}-${h.slice(20, 32)}`;
}

/** Same rule as ContentBlock.ToPlainText and ParsedDocument.PlainText. */
export function blockText(b) {
  if (b.type === 'List') return (b.items ?? []).join('. ');
  if (b.type === 'Table') return [(b.headers ?? []).join(' '), ...(b.rows ?? []).map((r) => r.join(' '))].filter((s) => s.length > 0).join('. ');
  return b.text ?? '';
}

export const plainText = (blocks) => blocks.map(blockText).filter((t) => t.length > 0).join('\n');

/** Blocks as the application stores them: null properties left out. */
export const compactBlock = (b) => Object.fromEntries(Object.entries(b).filter(([, v]) => v !== null && v !== undefined));

/** True when the URL is a page the AI pipeline indexes (the site's aiIndexPatterns). */
export const isIndexable = (url, patterns) => (patterns ?? []).some((p) => new RegExp(p).test(url));

/**
 * One exported document to a page row plus its version rows, with the versions in order and exactly one current.
 * Throws when the export is inconsistent (no current version, or the current number differs from `currentVersion`).
 */
export function toRows(doc) {
  const versions = [...doc.versions].sort((a, b) => a.versionNo - b.versionNo);
  const current = versions.filter((v) => v.isCurrent);
  if (current.length !== 1 || current[0].versionNo !== doc.currentVersion) {
    throw new Error(`${doc.url}: expected exactly one current version numbered ${doc.currentVersion}`);
  }

  const cur = current[0];
  const times = versions.map((v) => Date.parse(v.crawledAt));
  const page = {
    id: doc.id, site: doc.site, url: doc.url, url_hash: sha256(doc.url), status: doc.status,
    cur_id: versionId(doc.id, cur.versionNo), cur_no: cur.versionNo, title: cur.title, content_hash: cur.contentHash,
    first_seen: new Date(Math.min(...times)).toISOString(), last_seen: new Date(Math.max(...times)).toISOString(), crawl: cur.crawlId,
  };
  const rows = versions.map((v) => {
    const blocks = v.blocks.map(compactBlock);
    return {
      id: versionId(doc.id, v.versionNo), page_id: doc.id, version_no: v.versionNo, title: v.title, blocks, fields: v.fields ?? {},
      plain_text: plainText(v.blocks), content_hash: v.contentHash, crawl_id: v.crawlId, crawled_at: v.crawledAt,
    };
  });
  return { page, versions: rows };
}

/**
 * Picks `n` indexable documents, round-robin across the sites, for the pilot run; deterministic (export order).
 * `bySite` is { site: [doc, ...] }, `patterns` is { site: [regex, ...] }.
 */
export function pilot(bySite, patterns, n) {
  const queues = Object.entries(bySite).map(([site, docs]) => docs.filter((d) => d.status === 'Active' && isIndexable(d.url, patterns[site])));
  const picked = [];
  for (let i = 0; picked.length < n && queues.some((q) => i < q.length); i++) {
    for (const q of queues) if (i < q.length && picked.length < n) picked.push(q[i]);
  }
  return picked;
}

/** A dollar-quote tag that does not occur in the text. */
export function quoteTag(text) {
  let tag = 'imp';
  while (text.includes(`$${tag}$`)) tag += 'x';
  return `$${tag}$`;
}

/**
 * The whole import as one SQL transaction. Existing rows are never changed: every insert is ON CONFLICT DO NOTHING, and versions
 * are only added to pages with the exported id, so a re-run adds nothing and a page that exists under another id is left alone.
 */
export function buildSql(pages, versions) {
  const lit = (rows) => {
    const json = JSON.stringify(rows);
    const tag = quoteTag(json);
    return `${tag}${json}${tag}::jsonb`;
  };
  return `BEGIN;
INSERT INTO pages (id, site_key, url, url_hash, status, current_version_id, current_version_no, title, content_hash, first_seen_at, last_seen_at, last_crawl_id)
SELECT id, site, url, url_hash, status, cur_id, cur_no, title, content_hash, first_seen, last_seen, crawl
FROM jsonb_to_recordset(${lit(pages)}) AS p(id uuid, site text, url text, url_hash text, status text, cur_id uuid, cur_no int, title text, content_hash text, first_seen timestamptz, last_seen timestamptz, crawl uuid)
ON CONFLICT DO NOTHING;
INSERT INTO page_versions (id, page_id, version_no, title, blocks, fields, plain_text, content_hash, crawl_id, crawled_at)
SELECT v.id, v.page_id, v.version_no, v.title, v.blocks, v.fields, v.plain_text, v.content_hash, v.crawl_id, v.crawled_at
FROM jsonb_to_recordset(${lit(versions)}) AS v(id uuid, page_id uuid, version_no int, title text, blocks jsonb, fields jsonb, plain_text text, content_hash text, crawl_id uuid, crawled_at timestamptz)
WHERE EXISTS (SELECT 1 FROM pages p WHERE p.id = v.page_id)
ON CONFLICT DO NOTHING;
COMMIT;
`;
}
