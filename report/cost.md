# Cost report (last 365 days)

Source: `ai_usage` via `GET /api/v1/ai/usage?days=365`. A cache hit is a call with zero cost.

- Total spent: **$1.92** over 8332 paid calls
- Calls served from cache: 13064 of 21396 (61.1%)

## By purpose (job type)

| Purpose | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| Extract (ExtractGraph) | 13257 | 6991 | 16322610 | 1635263 | $1.74 |
| Ask (/ask answers and re-ranking) | 727 | 398 | 1508012 | 50133 | $0.1292 |
| Judge (judge, groundedness, entity-merge check) | 884 | 247 | 189047 | 27538 | $0.0326 |
| Index (EmbedChunks, graph node embeddings) | 6528 | 5428 | 1121209 | 0 | $0.0110 |

## By model

| Model | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| gpt-4o-mini-2024-07-18 | 7155 | 0 | 9537608 | 813612 | $1.91 |
| text-embedding-3-small | 6742 | 5577 | 1125463 | 0 | $0.0111 |
| gpt-4o-mini | 7499 | 7487 | 8477807 | 899322 | $0.0000 |

## By day

| Day | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |
|---|---:|---:|---:|---:|---:|
| 2026-12-15 | 15779 | 10427 | 11945890 | 1164121 | $1.17 |
| 2026-12-16 | 5617 | 2637 | 7194988 | 548813 | $0.7444 |
