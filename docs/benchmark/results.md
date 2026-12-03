Site `bookhaven-catalog`, 737 pages per run, 300 ms artificial latency per page, 2 concurrent jobs per worker.

| Workers | Time (s) | Pages / min | Speedup | Efficiency |
|---:|---:|---:|---:|---:|
| 1 | 145.2 | 305 | 1x | 100% |
| 2 | 83.5 | 530 | 1.74x | 87% |
| 4 | 46.4 | 952 | 3.13x | 78% |
| 8 | 34.1 | 1295 | 4.26x | 53% |
