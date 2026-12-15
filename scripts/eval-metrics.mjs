// Pure metric functions for the evaluation (no network): unit-tested in eval.test.mjs.

/** Normalises a URL for comparison (no fragment, no trailing slash, lower-case host). */
export function normUrl(url) {
  try {
    const u = new URL(url);
    u.hash = '';
    return (u.origin.toLowerCase() + u.pathname.replace(/\/+$/, '') + u.search).toLowerCase();
  } catch {
    return String(url ?? '').trim().toLowerCase();
  }
}

/**
 * Recall@k: the share of the expected source pages that appear in the first k retrieved sources.
 * Returns null when the question has no expected source (unanswerable questions), so it is left out of the average.
 */
export function recallAtK(expectedUrls, retrievedUrls, k = 5) {
  const expected = [...new Set((expectedUrls ?? []).map(normUrl))];
  if (expected.length === 0) return null;
  // distinct pages: several chunks (or graph facts) of one page count once
  const top = new Set([...new Set((retrievedUrls ?? []).map(normUrl))].slice(0, k));
  return expected.filter((u) => top.has(u)).length / expected.length;
}

export function mean(values) {
  const xs = values.filter((v) => v !== null && v !== undefined && !Number.isNaN(v));
  return xs.length === 0 ? null : xs.reduce((a, b) => a + b, 0) / xs.length;
}

/**
 * Aggregates per-question results. A result: { category, expected (bool: answerable), answered (bool), recall (number|null), correct (bool|null) }.
 * - recallAt5: mean over questions that have expected sources
 * - correctness: share of answerable questions judged correct (an unanswered answerable question counts as incorrect)
 * - groundedness: share of answered (non-refused) answers whose claims are all supported by their cited snippets (result.grounded)
 * - refusalRate: share of unanswerable questions the system refused (higher is better)
 * - falseRefusalRate: share of answerable questions the system refused
 */
export function summarize(results) {
  const answerable = results.filter((r) => r.expected);
  const unanswerable = results.filter((r) => !r.expected);
  const rate = (items, pred) => (items.length === 0 ? null : items.filter(pred).length / items.length);
  const byCategory = {};
  for (const category of [...new Set(results.map((r) => r.category))]) {
    const items = results.filter((r) => r.category === category);
    byCategory[category] = {
      n: items.length,
      recallAt5: mean(items.map((r) => r.recall)),
      correctness: rate(items.filter((r) => r.expected), (r) => r.correct === true),
      refusalRate: rate(items.filter((r) => !r.expected), (r) => !r.answered),
      groundedness: rate(items.filter((r) => r.answered && r.grounded !== null && r.grounded !== undefined), (r) => r.grounded === true),
    };
  }
  return {
    n: results.length,
    recallAt5: mean(results.map((r) => r.recall)),
    correctness: rate(answerable, (r) => r.correct === true),
    refusalRate: rate(unanswerable, (r) => !r.answered),
    groundedness: rate(results.filter((r) => r.answered && r.grounded !== null && r.grounded !== undefined), (r) => r.grounded === true),
    falseRefusalRate: rate(answerable, (r) => !r.answered),
    byCategory,
  };
}

/** Deterministic sample for the hand-check (every k-th item after a seeded shuffle). */
export function sample(items, n, seed = 17) {
  let s = seed;
  const rand = () => ((s = (s * 1664525 + 1013904223) % 4294967296) / 4294967296);
  const copy = [...items];
  for (let i = copy.length - 1; i > 0; i--) {
    const j = Math.floor(rand() * (i + 1));
    [copy[i], copy[j]] = [copy[j], copy[i]];
  }
  return copy.slice(0, n);
}

export const pct = (v) => (v === null || v === undefined ? 'n/a' : `${(v * 100).toFixed(1)}%`);

/**
 * Puts the per-mode runs side by side: { modes: {rag, graph: summary}, byCategory: {cat: {n, rag, graph}}, questions: [...] }.
 * `runs` is { rag?: {ranAt, summary, results}, graph?: {...} }; a mode that was not run is simply absent.
 */
export function combine(runs) {
  const modes = Object.keys(runs);
  const cats = [...new Set(modes.flatMap((m) => Object.keys(runs[m].summary.byCategory)))];
  const pick = (c) => ({ recallAt5: c?.recallAt5 ?? null, correctness: c?.correctness ?? null, groundedness: c?.groundedness ?? null, refusalRate: c?.refusalRate ?? null });
  const byCategory = Object.fromEntries(cats.map((cat) => [cat, {
    n: Math.max(...modes.map((m) => runs[m].summary.byCategory[cat]?.n ?? 0)),
    ...Object.fromEntries(modes.map((m) => [m, pick(runs[m].summary.byCategory[cat])])),
  }]));
  const ids = [...new Set(modes.flatMap((m) => runs[m].results.map((r) => r.id)))];
  const questions = ids.map((id) => {
    const first = modes.map((m) => runs[m].results.find((r) => r.id === id)).find(Boolean);
    return {
      id, category: first.category, question: first.question, expectedAnswer: first.expectedAnswer, goldStatus: first.goldStatus,
      ...Object.fromEntries(modes.map((m) => {
        const r = runs[m].results.find((x) => x.id === id);
        return [m, r && { answered: r.answered, answer: r.answer, citations: r.citations ?? [], recall: r.recall, correct: r.correct, grounded: r.grounded ?? null, error: r.error }];
      })),
    };
  });
  return {
    ranAt: Object.fromEntries(modes.map((m) => [m, runs[m].ranAt])),
    modes: Object.fromEntries(modes.map((m) => [m, runs[m].summary])),
    byCategory,
    questions,
  };
}
