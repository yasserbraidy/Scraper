# Cost report (last 365 days)

Source: `ai_usage` via `GET /api/v1/ai/usage?days=365`. A cache hit is a call with zero cost.

- Total spent: **$1.17** over 5352 paid calls
- Calls served from cache: 10427 of 15779 (66.1%)

## By purpose (job type)

| Purpose | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| Extract (ExtractGraph) | 9542 | 5280 | 10307071 | 1130189 | $1.09 |
| Ask (/ask answers and re-ranking) | 361 | 196 | 792230 | 21291 | $0.0643 |
| Judge (judge, groundedness, entity-merge check) | 392 | 61 | 84039 | 12641 | $0.0171 |
| Index (EmbedChunks, graph node embeddings) | 5484 | 4890 | 762550 | 0 | $0.0047 |

## By model

| Model | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| gpt-4o-mini-2024-07-18 | 4716 | 0 | 5840977 | 507603 | $1.17 |
| text-embedding-3-small | 5574 | 4950 | 764200 | 0 | $0.0047 |
| gpt-4o-mini | 5489 | 5477 | 5340713 | 656518 | $0.0000 |

## By day

| Day | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| 2026-12-15 | 15779 | 10427 | 11945890 | 1164121 | $1.17 |
