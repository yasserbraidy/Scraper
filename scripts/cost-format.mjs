// Formats the GET /api/v1/ai/usage report as Markdown (pure, no network; tested in cost.test.mjs).
const usd = (v) => `$${v.toFixed(v < 1 ? 4 : 2)}`;
const row = (key, t) => `| ${key} | ${t.calls} | ${t.cacheHits} | ${t.inputTokens} | ${t.outputTokens} | ${usd(t.costUsd)} |`;
const head = (first) => [`| ${first} | Calls | Cache hits | Input tokens | Output tokens | Cost (USD) |`, '|---|---:|---:|---:|---:|---:|'];

/** `purposeNames` maps a ledger purpose to the queued job that makes those calls. */
export function costMarkdown(report, days, purposeNames = {}) {
  const ratio = report.total.calls === 0 ? null : report.total.cacheHits / report.total.calls;
  return [
    `# Cost report (last ${days} days)`,
    '',
    `Source: \`ai_usage\` via \`GET /api/v1/ai/usage?days=${days}\`. A cache hit is a call with zero cost.`,
    '',
    `- Total spent: **${usd(report.real.costUsd)}** over ${report.real.calls} paid calls`,
    `- Calls served from cache: ${report.cached.calls} of ${report.total.calls} (${ratio === null ? 'n/a' : `${(ratio * 100).toFixed(1)}%`})`,
    '',
    '## By purpose (job type)',
    '',
    ...head('Purpose'),
    ...report.byPurpose.map((g) => row(purposeNames[g.key] ? `${g.key} (${purposeNames[g.key]})` : g.key, g.totals)),
    '',
    '## By model',
    '',
    ...head('Model'),
    ...report.byModel.map((g) => row(g.key, g.totals)),
    '',
    '## By day',
    '',
    ...head('Day'),
    ...report.byDay.map((g) => row(g.key, g.totals)),
    '',
  ].join('\n');
}
