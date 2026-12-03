// Run with: node --test scripts/*.test.mjs
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { decide } from './autoscale.mjs';

const policy = { min: 1, max: 8, jobsPerWorker: 20 };
const at = (now, lowSince = null) => ({ now, lowSince, cooldownMs: 60_000 });

test('scales up immediately to ceil(backlog / jobsPerWorker)', () => {
  const d = decide({ ready: 90, retrying: 0 }, 1, policy, at(0));
  assert.equal(d.target, 5);
});

test('never exceeds the maximum', () => {
  assert.equal(decide({ ready: 10_000, retrying: 0 }, 2, policy, at(0)).target, 8);
});

test('retrying jobs count towards the backlog', () => {
  assert.equal(decide({ ready: 10, retrying: 40 }, 1, policy, at(0)).target, 3);
});

test('keeps the minimum when the queue is empty and nothing is running above it', () => {
  assert.equal(decide({ ready: 0, retrying: 0 }, 1, policy, at(0)).target, 1);
});

test('does not scale down before the cooldown has passed', () => {
  const first = decide({ ready: 0, retrying: 0 }, 4, policy, at(1000));
  assert.equal(first.target, 4);
  assert.equal(first.lowSince, 1000);
  assert.equal(decide({ ready: 0, retrying: 0 }, 4, policy, at(30_000, first.lowSince)).target, 4);
});

test('scales down one worker at a time after the cooldown', () => {
  const d = decide({ ready: 0, retrying: 0 }, 4, policy, at(61_000, 1000));
  assert.equal(d.target, 3);
  assert.equal(d.lowSince, 61_000, 'cooldown restarts after each step');
});

test('a backlog returning during the cooldown resets it', () => {
  const d = decide({ ready: 100, retrying: 0 }, 4, policy, at(20_000, 1000));
  assert.equal(d.target, 5);
  assert.equal(d.lowSince, null);
});
