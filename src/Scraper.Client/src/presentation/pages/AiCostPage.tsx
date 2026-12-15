import { useState } from 'react';
import { useAiUsage } from '../../application/hooks';
import type { AiTotals, AiUsageGroup } from '../../domain/models';
import { ErrorBox, Loading, PageHeader } from '../components/common';

const usd = (v: number) => `$${v.toFixed(v < 1 ? 4 : 2)}`;

function Table({ title, rows }: { title: string; rows: AiUsageGroup[] }) {
  return (
    <section className="card">
      <h3>{title}</h3>
      <table className="table">
        <thead>
          <tr>
            <th>{title.replace('By ', '')}</th>
            <th>Calls</th>
            <th>Cache hits</th>
            <th>Tokens in / out</th>
            <th>Cost</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((r) => (
            <tr key={r.key}>
              <td>{r.key}</td>
              <td>{r.totals.calls}</td>
              <td>{r.totals.cacheHits}</td>
              <td>
                {r.totals.inputTokens} / {r.totals.outputTokens}
              </td>
              <td>{usd(r.totals.costUsd)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}

function Stat({ label, totals }: { label: string; totals: AiTotals }) {
  return (
    <div className="stat">
      <span>{label}</span>
      <strong>{usd(totals.costUsd)}</strong>
      <small>{totals.calls} calls</small>
    </div>
  );
}

export function AiCostPage() {
  const [days, setDays] = useState(30);
  const usage = useAiUsage(days);
  const u = usage.data;
  const ratio = u && u.total.calls > 0 ? u.total.cacheHits / u.total.calls : 0;
  return (
    <>
      <PageHeader title="AI cost" subtitle="Every model call is recorded: indexing, extraction, answers and judging. Cache hits cost nothing." />
      <label className="ask-options">
        Last
        <select aria-label="Days" value={days} onChange={(e) => setDays(Number.parseInt(e.target.value, 10))}>
          {[1, 7, 30, 90].map((d) => (
            <option key={d} value={d}>
              {d} days
            </option>
          ))}
        </select>
      </label>
      {usage.isLoading && <Loading />}
      {usage.isError && <ErrorBox error={usage.error} />}
      {u && (
        <>
          <div className="stats">
            <Stat label="Total spent" totals={u.real} />
            <Stat label="Served from cache" totals={u.cached} />
            <div className="stat">
              <span>Cache hit ratio</span>
              <strong>{(ratio * 100).toFixed(1)}%</strong>
              <small>{u.total.calls} calls in total</small>
            </div>
          </div>
          <Table title="By purpose" rows={u.byPurpose} />
          <Table title="By model" rows={u.byModel} />
          <Table title="By day" rows={u.byDay} />
        </>
      )}
    </>
  );
}
