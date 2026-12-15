# Cost report (last 365 days)

Source: `ai_usage` via `GET /api/v1/ai/usage?days=365`. A cache hit is a call with zero cost.

- Total spent: **$0.2897** over 1893 paid calls
- Calls served from cache: 5229 of 7122 (73.4%)

## By purpose (job type)

| Purpose | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| Extract (ExtractGraph) | 6154 | 4888 | 5519851 | 797029 | $0.2513 |
| Ask (/ask answers and re-ranking) | 89 | 5 | 152131 | 4276 | $0.0253 |
| Judge (judge, groundedness, entity-merge check) | 185 | 22 | 39746 | 6030 | $0.0084 |
| Index (EmbedChunks, graph node embeddings) | 694 | 314 | 266285 | 0 | $0.0047 |

## By model

| Model | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| gpt-4o-mini-2024-07-18 | 1471 | 0 | 1302599 | 171837 | $0.2850 |
| text-embedding-3-small | 729 | 319 | 266942 | 0 | $0.0047 |
| gpt-4o-mini | 4922 | 4910 | 4408472 | 635498 | $0.0000 |

## By day

| Day | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| 2026-12-15 | 7122 | 5229 | 5978013 | 807335 | $0.2897 |
