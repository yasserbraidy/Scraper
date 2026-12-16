import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { normUrl, recallAtK, summarize, sample, mean, combine } from './eval-metrics.mjs';

test('normUrl ignores fragments, trailing slashes and host case', () => {
  assert.equal(normUrl('https://Example.com/a/b/#x'), normUrl('https://example.com/a/b'));
});

test('recallAtK counts expected pages found in the first k sources only', () => {
  const expected = ['https://a.test/1', 'https://a.test/2'];
  const retrieved = ['https://a.test/9', 'https://a.test/1', 'x', 'y', 'z', 'https://a.test/2'];
  assert.equal(recallAtK(expected, retrieved, 5), 0.5);
  assert.equal(recallAtK(expected, retrieved, 6), 1);
});

test('recallAtK is null (excluded) for questions with no expected source', () => {
  assert.equal(recallAtK([], ['https://a.test/1']), null);
  assert.equal(mean([1, null, 0.5]), 0.75);
});

test('summarize computes correctness over answerable and refusal rate over unanswerable questions', () => {
  const results = [
    { category: 'single-fact', expected: true, answered: true, recall: 1, correct: true },
    { category: 'single-fact', expected: true, answered: true, recall: 0, correct: false },
    { category: 'single-fact', expected: true, answered: false, recall: 1, correct: false },
    { category: 'unanswerable', expected: false, answered: false, recall: null, correct: null },
    { category: 'unanswerable', expected: false, answered: true, recall: null, correct: null },
  ];
  const s = summarize(results);
  assert.equal(s.recallAt5, 2 / 3);
  assert.equal(s.correctness, 1 / 3);
  assert.equal(s.refusalRate, 0.5);
  assert.equal(s.falseRefusalRate, 1 / 3);
  assert.equal(s.byCategory.unanswerable.refusalRate, 0.5);
});

test('summarize computes groundedness over answers that were given', () => {
  const s = summarize([
    { category: 'a', expected: true, answered: true, recall: 1, correct: true, grounded: true },
    { category: 'a', expected: true, answered: true, recall: 1, correct: true, grounded: false },
    { category: 'a', expected: true, answered: false, recall: 1, correct: false, grounded: null },
  ]);
  assert.equal(s.groundedness, 0.5);
});

test('sample is deterministic and has the requested size', () => {
  const items = Array.from({ length: 30 }, (_, i) => i);
  assert.deepEqual(sample(items, 10), sample(items, 10));
  assert.equal(new Set(sample(items, 10)).size, 10);
});

test('eval/questions.json has the required mix of 30 questions', () => {
  const qs = JSON.parse(readFileSync(new URL('../eval/questions.json', import.meta.url), 'utf8'));
  const count = (c) => qs.filter((q) => q.category === c).length;
  assert.equal(qs.length, 30);
  assert.deepEqual(
    ['single-fact', 'multi-source', 'multi-hop', 'listing', 'unanswerable'].map(count),
    [10, 6, 8, 2, 4],
  );
  for (const q of qs) {
    assert.ok(q.id && q.question && q.expected_answer, q.id);
    assert.ok(['needs human check', 'verified against stored chunks (auto)', 'human checked'].includes(q.gold_status), `${q.id} gold answer must be marked`);
    assert.ok(q.category === 'unanswerable' || q.source_urls.length > 0, `${q.id} needs source urls`);
  }
});

test('combine puts the modes side by side per category and per question', () => {
  const run = (answered, correct) => {
    const results = [{ id: 'q1', category: 'single-fact', question: 'Q', expected: true, answered, recall: 1, correct, grounded: true, citations: [] }];
    return { ranAt: 't', summary: summarize(results), results };
  };
  const all = combine({ rag: run(true, true), graph: run(false, false) });
  assert.equal(all.byCategory['single-fact'].rag.correctness, 1);
  assert.equal(all.byCategory['single-fact'].graph.correctness, 0);
  assert.equal(all.questions[0].graph.answered, false);
  assert.deepEqual(Object.keys(combine({ rag: run(true, true) }).modes), ['rag']);
});
