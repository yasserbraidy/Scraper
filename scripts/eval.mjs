import './load-env.mjs';
// Evaluation runner (Part B):  node scripts/eval.mjs [--mode rag|graph] [--only q01,q02] [--no-judge] [--sample 10]
//
// For every question in eval/questions.json it calls POST /api/v1/ask and reports
//   Recall@5 (expected source pages found in the first 5 retrieved), answer correctness (LLM judge, POST /api/v1/eval/judge)
//   and the refusal rate on the unanswerable questions. Results go to eval/results.<mode>.json and, with every mode run so far side by side per category, to eval/results.json; --sample N also writes
//   eval/handcheck.<mode>.md with N random answers to grade by hand (the judge is checked against the human).
//
// Credentials come from the environment only (EVAL_EMAIL/EVAL_PASSWORD, or SEED_ADMIN_EMAIL/SEED_ADMIN_PASSWORD); this
// script never reads .env or any key file. API_URL defaults to http://localhost:8080.
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { recallAtK, summarize, sample, pct, combine } from './eval-metrics.mjs';

const args = process.argv.slice(2);
const opt = (name, fallback) => { const i = args.indexOf(`--${name}`); return i < 0 ? fallback : (args[i + 1] ?? true); };
const mode = opt('mode', 'rag');
const only = opt('only', null)?.split(',');
const judgeOn = !args.includes('--no-judge');
const handN = Number(opt('sample', 0));
const base = process.env.API_URL ?? 'http://localhost:8080';
const email = process.env.EVAL_EMAIL ?? process.env.SEED_ADMIN_EMAIL;
const password = process.env.EVAL_PASSWORD ?? process.env.SEED_ADMIN_PASSWORD;
if (!email || !password) {
  console.error('Set EVAL_EMAIL and EVAL_PASSWORD (or SEED_ADMIN_EMAIL / SEED_ADMIN_PASSWORD) in the environment.');
  process.exit(2);
}

const login = await fetch(`${base}/api/v1/auth/login`, {
  method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email, password }),
}).then((r) => r.json());
const token = (login.payload ?? login).accessToken;
if (!token) { console.error('Login failed.'); process.exit(2); }
const headers = { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` };
const post = async (path, body) => {
  const res = await fetch(`${base}/api/v1${path}`, { method: 'POST', headers, body: JSON.stringify(body) });
  const json = await res.json().catch(() => ({}));
  return { ok: res.ok && json.status !== false, payload: json.payload, message: json.message };
};

const questions = JSON.parse(readFileSync(new URL('../eval/questions.json', import.meta.url), 'utf8'))
  .filter((q) => !only || only.includes(q.id));
const results = [];
for (const q of questions) {
  const asked = await post('/ask', { question: q.question, mode });
  const expected = q.category !== 'unanswerable';
  const r = { id: q.id, category: q.category, question: q.question, expectedAnswer: q.expected_answer, goldStatus: q.gold_status, expected };
  if (!asked.ok) {
    Object.assign(r, { error: asked.message, answered: false, answer: '', recall: expected ? 0 : null, correct: expected ? false : null, grounded: null });
  } else {
    const a = asked.payload;
    Object.assign(r, {
      answered: a.answered, answer: a.answer, citations: a.citations.map((c) => c.url),
      retrievedTop5: a.sources.slice(0, 5).map((s) => s.url), recall: recallAtK(q.source_urls, a.sources.map((s) => s.url), 5),
      retrieval: a.stats.retrieval, topDistance: a.stats.topDistance ?? null, sourceCount: a.sources.length,
    });
    // Groundedness applies to every answer the system gave, answerable question or not.
    if (a.answered && judgeOn && a.citations.length > 0) {
      const g = await post('/eval/grounded', { answer: a.answer, snippets: a.citations.map((c) => c.snippet) });
      r.grounded = g.ok ? g.payload.grounded : null;
      r.groundedReason = g.ok ? g.payload.reason : g.message;
    } else r.grounded = a.answered ? false : null; // an answer with no citation at all is not grounded
    // Every question gets a judge reason: the judge's own when it graded the answer, otherwise why it was not graded.
    if (!expected) {
      r.correct = null;
      r.judgeReason = a.answered ? 'Unanswerable question, but the system answered (not graded by the judge).' : 'Unanswerable question, the system refused as expected (not graded by the judge).';
    } else if (!a.answered) {
      r.correct = false;
      r.judgeReason = `Not graded: the system refused (retrieval: ${a.stats.retrieval}).`;
    } else if (judgeOn) {
      const j = await post('/eval/judge', { question: q.question, expected: q.expected_answer, actual: a.answer });
      r.correct = j.ok ? j.payload.correct : null;
      r.judgeReason = j.ok ? j.payload.reason : j.message;
    } else { r.correct = null; r.judgeReason = 'Not graded (--no-judge).'; }
  }
  results.push(r);
  console.log(`${q.id} ${q.category.padEnd(13)} answered=${r.answered} recall=${r.recall ?? '-'} correct=${r.correct ?? '-'} grounded=${r.grounded ?? '-'}`);
}

const summary = summarize(results);
writeFileSync(new URL(`../eval/results.${mode}.json`, import.meta.url), JSON.stringify({ mode, ranAt: new Date().toISOString(), summary, results }, null, 2));
// eval/results.json: whichever modes have been run so far, side by side, per category and per question.
const runs = {};
for (const m of ['rag', 'graph']) {
  const f = new URL(`../eval/results.${m}.json`, import.meta.url);
  if (existsSync(f)) runs[m] = JSON.parse(readFileSync(f, 'utf8'));
}
writeFileSync(new URL('../eval/results.json', import.meta.url), JSON.stringify(combine(runs), null, 2) + '\n');

console.log(`\nMode ${mode}: ${summary.n} questions`);
console.log(`Recall@5          ${pct(summary.recallAt5)}`);
console.log(`Correctness       ${pct(summary.correctness)} (judge)`);
console.log(`Groundedness     ${pct(summary.groundedness)} of answers fully supported by their citations`);
console.log(`Refusal rate      ${pct(summary.refusalRate)} on unanswerable`);
console.log(`False refusals    ${pct(summary.falseRefusalRate)} on answerable`);
for (const [c, s] of Object.entries(summary.byCategory)) {
  console.log(`  ${c.padEnd(13)} n=${s.n} recall=${pct(s.recallAt5)} correct=${pct(s.correctness)} grounded=${pct(s.groundedness)} refusal=${pct(s.refusalRate)}`);
}

if (handN > 0) {
  const picked = sample(results.filter((r) => r.expected), handN);
  const md = ['# Hand-check sample', '', 'Grade each answer yourself (correct / wrong) and compare with the judge.', '',
    ...picked.flatMap((r) => [`## ${r.id} (${r.category})`, `Question: ${r.question}`, `Expected: ${r.expectedAnswer}`, `Answer: ${r.answer || '(refused)'}`,
      `Judge: ${r.correct} ${r.judgeReason ?? ''}`, 'Human: [ ] correct  [ ] wrong', ''])];
  writeFileSync(new URL(`../eval/handcheck.${mode}.md`, import.meta.url), md.join('\n'));
  console.log(`\nWrote eval/handcheck.${mode}.md (${picked.length} answers to grade by hand)`);
}
