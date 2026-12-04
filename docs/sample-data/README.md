# Sample data

Cleaned documents exported with `node scripts/export-sample.mjs` (`GET /api/v1/export/documents?site=<key>`).
One JSON object per line: `id`, `site`, `url`, `status`, `currentVersion` and `versions[]`, each version with its
content hash, fields, structured blocks (headings, paragraphs, lists, tables) and links.

| Site | Documents | With several versions | Highest version |
|---|---:|---:|---:|
| weworkremotely | 120 | 10 | v5 |
| arbeitnow | 120 | 10 | v3 |
| remoteok | 120 | 10 | v3 |

These are public job postings crawled
politely for this academic project; they stay the property of their publishers and are included only as a sample.
