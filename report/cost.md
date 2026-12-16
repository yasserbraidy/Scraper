# Cost report (last 365 days)

Source: `ai_usage` via `GET /api/v1/ai/usage?days=365`. A cache hit is a call with zero cost.

- Total spent: **$1.20** over 5498 paid calls
- Calls served from cache: 10452 of 15950 (65.5%)

## By purpose (job type)

| Purpose | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| Extract (ExtractGraph) | 9542 | 5280 | 10307071 | 1130189 | $1.09 |
| Ask (/ask answers and re-ranking) | 450 | 220 | 957739 | 26167 | $0.0920 |
| Judge (judge, groundedness, entity-merge check) | 474 | 62 | 100689 | 15083 | $0.0210 |
| Index (EmbedChunks, graph node embeddings) | 5484 | 4890 | 762550 | 0 | $0.0047 |

## By model

| Model | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| gpt-4o-mini-2024-07-18 | 4856 | 0 | 6022394 | 514900 | $1.20 |
| text-embedding-3-small | 5604 | 4974 | 764777 | 0 | $0.0047 |
| gpt-4o-mini | 5490 | 5478 | 5340878 | 656539 | $0.0000 |

## By day

| Day | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| 2026-12-15 | 15779 | 10427 | 11945890 | 1164121 | $1.17 |
| 2026-12-16 | 171 | 25 | 182159 | 7318 | $0.0316 |
