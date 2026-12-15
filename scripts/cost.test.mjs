import { test } from 'node:test';
import assert from 'node:assert/strict';
import { costMarkdown } from './cost-format.mjs';

const t = (calls, cacheHits, inputTokens, outputTokens, costUsd) => ({ calls, cacheHits, inputTokens, outputTokens, costUsd });

test('costMarkdown reports totals, cache ratio and per-purpose rows with the job names', () => {
  const md = costMarkdown({
    total: t(10, 4, 1000, 200, 0.5), real: t(6, 0, 700, 150, 0.5), cached: t(4, 4, 300, 50, 0),
    byPurpose: [{ key: 'Index', totals: t(10, 4, 1000, 200, 0.5) }], byModel: [{ key: 'm', totals: t(10, 4, 1000, 200, 0.5) }], byDay: [],
  }, 30, { Index: 'EmbedChunks' });
  assert.match(md, /Total spent: \*\*\$0\.5000\*\* over 6 paid calls/);
  assert.match(md, /4 of 10 \(40\.0%\)/);
  assert.match(md, /\| Index \(EmbedChunks\) \| 10 \| 4 \| 1000 \| 200 \| \$0\.5000 \|/);
});

test('costMarkdown copes with an empty ledger', () => {
  const z = t(0, 0, 0, 0, 0);
  assert.match(costMarkdown({ total: z, real: z, cached: z, byPurpose: [], byModel: [], byDay: [] }, 7), /n\/a/);
});
