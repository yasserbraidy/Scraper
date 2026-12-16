# Cost report (last 365 days)

Source: `ai_usage` via `GET /api/v1/ai/usage?days=365`. A cache hit is a call with zero cost.

- Total spent: **$1.91** over 8304 paid calls
- Calls served from cache: 12732 of 21036 (60.5%)

## By purpose (job type)

| Purpose | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| Extract (ExtractGraph) | 13257 | 6991 | 16322610 | 1635263 | $1.74 |
| Ask (/ask answers and re-ranking) | 549 | 232 | 1152404 | 34784 | $0.1252 |
| Judge (judge, groundedness, entity-merge check) | 702 | 81 | 150660 | 22210 | $0.0318 |
| Index (EmbedChunks, graph node embeddings) | 6528 | 5428 | 1121209 | 0 | $0.0110 |

## By model

| Model | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| gpt-4o-mini-2024-07-18 | 7131 | 0 | 9511364 | 812232 | $1.90 |
| text-embedding-3-small | 6682 | 5521 | 1124142 | 0 | $0.0111 |
| gpt-4o-mini | 7223 | 7211 | 8111377 | 880025 | $0.0000 |

## By day

| Day | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| 2026-12-15 | 15779 | 10427 | 11945890 | 1164121 | $1.17 |
| 2026-12-16 | 5257 | 2305 | 6800993 | 528136 | $0.7397 |
