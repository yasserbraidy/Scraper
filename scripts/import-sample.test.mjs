import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { buildSql, compactBlock, isIndexable, pilot, plainText, quoteTag, toRows, versionId } from './import-sample-lib.mjs';

const doc = (over = {}) => ({
  id: '11111111-1111-4111-8111-111111111111', site: 's', url: 'https://s.test/a', status: 'Active', currentVersion: 2,
  versions: [
    { versionNo: 2, title: 'B', contentHash: 'h2', crawledAt: '2026-12-03T10:00:00+00:00', crawlId: 'c2', isCurrent: true, blocks: [{ type: 'Paragraph', text: 'new', level: null }], fields: { company: 'Acme' } },
    { versionNo: 1, title: 'A', contentHash: 'h1', crawledAt: '2026-12-01T10:00:00+00:00', crawlId: 'c1', isCurrent: false, blocks: [{ type: 'List', items: ['x', 'y'], ordered: false }], fields: {} },
  ],
  ...over,
});

test('toRows keeps versions in order, flags the current one on the page and uses the export timestamps and hashes', () => {
  const { page, versions } = toRows(doc());
  assert.deepEqual(versions.map((v) => v.version_no), [1, 2]);
  assert.equal(page.cur_id, versions[1].id);
  assert.equal(page.cur_no, 2);
  assert.equal(page.content_hash, 'h2');
  assert.equal(page.first_seen, '2026-12-01T10:00:00.000Z');
  assert.equal(page.last_seen, '2026-12-03T10:00:00.000Z');
  assert.deepEqual(versions.map((v) => v.content_hash), ['h1', 'h2']);
  assert.notEqual(versions[0].id, versions[1].id);
});

test('toRows rejects an export without exactly one current version of the stated number', () => {
  assert.throws(() => toRows(doc({ currentVersion: 1 })));
});

test('ids are deterministic so a re-run produces the same rows', () => {
  assert.equal(versionId('a', 1), versionId('a', 1));
  assert.match(versionId('a', 1), /^[0-9a-f]{8}-[0-9a-f]{4}-5[0-9a-f]{3}-a[0-9a-f]{3}-[0-9a-f]{12}$/);
});

test('plain text and blocks follow the application: lists joined by ". ", nulls left out', () => {
  assert.equal(plainText([{ type: 'Paragraph', text: 'a' }, { type: 'List', items: ['x', 'y'] }, { type: 'Paragraph', text: '' }]), 'a\nx. y');
  assert.deepEqual(compactBlock({ type: 'Heading', text: 'T', level: 1, items: null }), { type: 'Heading', text: 'T', level: 1 });
});

test('the SQL is one transaction and only ever inserts with ON CONFLICT DO NOTHING', () => {
  const sql = buildSql([toRows(doc()).page], toRows(doc()).versions);
  assert.ok(sql.startsWith('BEGIN;') && sql.trimEnd().endsWith('COMMIT;'));
  assert.equal((sql.match(/ON CONFLICT DO NOTHING/g) ?? []).length, 2);
  assert.doesNotMatch(sql, /\b(UPDATE|DELETE|TRUNCATE|DROP)\b/i);
});

test('the dollar-quote tag never occurs in the data', () => {
  assert.equal(quoteTag('plain'), '$imp$');
  assert.equal(quoteTag('has $imp$ in it'), '$impx$');
});

test('pilot picks indexable active documents round-robin across the sites', () => {
  const mk = (site, n) => Array.from({ length: n }, (_, i) => ({ site, url: `https://${site}.test/jobs/${i}`, status: 'Active' }));
  const picked = pilot({ a: mk('a', 5), b: mk('b', 5) }, { a: ['/jobs/'], b: ['/jobs/'] }, 4);
  assert.deepEqual(picked.map((d) => d.site), ['a', 'b', 'a', 'b']);
  assert.equal(pilot({ a: mk('a', 1) }, { a: ['/nomatch/'] }, 3).length, 0);
});

test('every document of the real sample converts and has one current version', () => {
  for (const site of ['weworkremotely', 'arbeitnow', 'remoteok']) {
    const lines = readFileSync(new URL(`../docs/sample-data/${site}.ndjson`, import.meta.url), 'utf8').split('\n').filter(Boolean);
    for (const l of lines) assert.doesNotThrow(() => toRows(JSON.parse(l)));
  }
  assert.ok(isIndexable('https://weworkremotely.com/company/x', ['^https://weworkremotely\\.com/company/[a-z0-9-]+$']));
});
