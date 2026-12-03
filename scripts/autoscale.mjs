// Queue-length autoscaler for the worker service (bonus).
//
//   node scripts/autoscale.mjs            # runs until Ctrl+C
//
// Every POLL_SECONDS it reads the public GET /api/v1/health (queue length and live workers) and runs
// `docker compose up -d --scale worker=N --no-recreate worker` when the wanted count differs from the running one.
// Scale up is immediate (backlog is waiting); scale down happens only after the backlog has stayed low for
// COOLDOWN_SECONDS, and by one worker at a time, so a short lull between crawls does not kill busy workers.
// A worker killed on scale-down is safe: RabbitMQ redelivers its unacknowledged job and upserts are idempotent.
//
// Environment: API_URL (http://localhost:8080) MIN_WORKERS (1) MAX_WORKERS (8) JOBS_PER_WORKER (20)
//              POLL_SECONDS (5) COOLDOWN_SECONDS (60) DRY_RUN (set to log decisions without scaling)
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

/**
 * Pure scaling decision, exported for tests.
 * @param {{ready:number, retrying:number}} queue  jobs waiting (ready) and delayed for retry
 * @param {number} current                           workers running now
 * @param {{min:number, max:number, jobsPerWorker:number}} policy
 * @param {{lowSince:number|null, now:number, cooldownMs:number}} state  when demand first dropped below `current`
 * @returns {{target:number, lowSince:number|null, reason:string}}
 */
export function decide(queue, current, policy, state) {
  const backlog = queue.ready + queue.retrying;
  const wanted = Math.min(policy.max, Math.max(policy.min, Math.ceil(backlog / policy.jobsPerWorker)));

  if (wanted > current) {
    return { target: wanted, lowSince: null, reason: `backlog ${backlog} needs ${wanted} workers` };
  }
  if (wanted < current) {
    const since = state.lowSince ?? state.now;
    if (state.now - since >= state.cooldownMs) {
      return { target: current - 1, lowSince: state.now, reason: `backlog ${backlog} low for the cooldown, removing one worker` };
    }
    return { target: current, lowSince: since, reason: `backlog ${backlog} low, waiting for the cooldown` };
  }
  return { target: current, lowSince: null, reason: `backlog ${backlog}, ${current} workers is right` };
}

async function main() {
  const api = process.env.API_URL ?? 'http://localhost:8080';
  const policy = {
    min: Number(process.env.MIN_WORKERS ?? 1),
    max: Number(process.env.MAX_WORKERS ?? 8),
    jobsPerWorker: Number(process.env.JOBS_PER_WORKER ?? 20),
  };
  const pollMs = Number(process.env.POLL_SECONDS ?? 5) * 1000;
  const cooldownMs = Number(process.env.COOLDOWN_SECONDS ?? 60) * 1000;
  let lowSince = null;
  let current = null;

  console.log(`autoscaler: ${policy.min}..${policy.max} workers, ${policy.jobsPerWorker} queued jobs per worker, cooldown ${cooldownMs / 1000}s`);
  for (;;) {
    try {
      const res = await fetch(`${api}/api/v1/health`);
      const { payload: h } = await res.json();
      current ??= h.activeWorkerCount || policy.min;
      const d = decide(h.queue, current, policy, { lowSince, now: Date.now(), cooldownMs });
      lowSince = d.lowSince;
      console.log(`[${new Date().toISOString().slice(11, 19)}] queue=${h.queue.ready}+${h.queue.retrying} workers=${current}: ${d.reason}`);
      if (d.target !== current) {
        if (!process.env.DRY_RUN) {
          execFileSync('docker', ['compose', 'up', '-d', '--no-recreate', '--scale', `worker=${d.target}`, 'worker'], { stdio: 'inherit' });
        }
        console.log(`  scaled ${current} -> ${d.target}`);
        current = d.target;
      }
    } catch (e) {
      console.error('autoscaler:', e.message);
    }
    await new Promise((r) => setTimeout(r, pollMs));
  }
}

if (process.argv[1] === fileURLToPath(import.meta.url)) await main();
