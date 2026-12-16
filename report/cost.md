# Cost report (last 365 days)

Source: `ai_usage` via `GET /api/v1/ai/usage?days=365`. A cache hit is a call with zero cost.

- Total spent: **$1.91** over 8318 paid calls
- Calls served from cache: 12896 of 21214 (60.8%)

## By purpose (job type)

| Purpose | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| Extract (ExtractGraph) | 13257 | 6991 | 16322610 | 1635263 | $1.74 |
| Ask (/ask answers and re-ranking) | 638 | 315 | 1331645 | 42828 | $0.1270 |
| Judge (judge, groundedness, entity-merge check) | 791 | 162 | 169735 | 24821 | $0.0321 |
| Index (EmbedChunks, graph node embeddings) | 6528 | 5428 | 1121209 | 0 | $0.0110 |

## By model

| Model | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| gpt-4o-mini-2024-07-18 | 7143 | 0 | 9523591 | 812692 | $1.90 |
| text-embedding-3-small | 6712 | 5549 | 1124789 | 0 | $0.0111 |
| gpt-4o-mini | 7359 | 7347 | 8296819 | 890220 | $0.0000 |

## By day

| Day | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| 2026-12-15 | 15779 | 10427 | 11945890 | 1164121 | $1.17 |
| 2026-12-16 | 5435 | 2469 | 6999309 | 538791 | $0.7418 |
