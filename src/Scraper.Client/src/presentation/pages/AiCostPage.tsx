import { useState } from 'react';
import { useAiUsage } from '../../application/hooks';
import type { AiUsageGroup } from '../../domain/models';
import { AiSummaryCards, num, short, usd } from '../components/aiStats';
import { Empty, ErrorBox, Loading, PageHeader } from '../components/common';

function Share({ value, max, tone }: { value: number; max: number; tone?: 'ok' }) {
  const pct = max > 0 ? Math.max(value > 0 ? 2 : 0, (value / max) * 100) : 0;
  return (
    <span className={`share${tone ? ` share-${tone}` : ''}`} aria-hidden="true">
      <span style={{ width: `${pct}%` }} />
    </span>
  );
}

function UsageTable({ title, rows, mono }: { title: string; rows: AiUsageGroup[]; mono?: boolean }) {
  const maxCost = Math.max(0, ...rows.map((r) => r.totals.costUsd));
  const totalCost = rows.reduce((s, r) => s + r.totals.costUsd, 0);
  return (
    <section className="panel">
      <div className="panel-head">
        <div>
          <h2>{title}</h2>
          <div className="sub">
            {rows.length} {rows.length === 1 ? 'row' : 'rows'} · {usd(totalCost)} paid
          </div>
        </div>
      </div>
      <div className="panel-body flush">
        {rows.length === 0 ? (
          <Empty>No calls in this period.</Empty>
        ) : (
          <div className="table-wrap">
            <table className="usage-table">
              <thead>
                <tr>
                  <th>{title.replace('By ', '')}</th>
                  <th className="num">Calls</th>
                  <th>Cache hits</th>
                  <th className="num">Tokens in / out</th>
                  <th className="num">Cost</th>
                  <th>Share of spend</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((r) => {
                  const hit = r.totals.calls > 0 ? r.totals.cacheHits / r.totals.calls : 0;
                  return (
                    <tr key={r.key}>
                      <td className={mono ? 'mono' : undefined}>{r.key}</td>
                      <td className="num">{num(r.totals.calls)}</td>
                      <td>
                        <span className="hit">
                          <Share value={hit} max={1} tone="ok" />
                          <span>{(hit * 100).toFixed(0)}%</span>
                        </span>
                      </td>
                      <td className="num" title={`${num(r.totals.inputTokens)} in / ${num(r.totals.outputTokens)} out`}>
                        {short(r.totals.inputTokens)} / {short(r.totals.outputTokens)}
                      </td>
                      <td className="num strong">{usd(r.totals.costUsd)}</td>
                      <td>
                        <span className="hit">
                          <Share value={r.totals.costUsd} max={maxCost} />
                          <span>{totalCost > 0 ? ((r.totals.costUsd / totalCost) * 100).toFixed(0) : 0}%</span>
                        </span>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </section>
  );
}

type Metric = 'cost' | 'calls';

/** One bar per day: what it cost (default) or how many calls ran. Hover or focus a bar for the exact numbers. */
function DayChart({ rows }: { rows: AiUsageGroup[] }) {
  const [metric, setMetric] = useState<Metric>('cost');
  if (rows.length === 0) return null;
  const sorted = [...rows].sort((a, b) => a.key.localeCompare(b.key));
  const value = (r: AiUsageGroup) => (metric === 'cost' ? r.totals.costUsd : r.totals.calls);
  const max = Math.max(...sorted.map(value), 0);
  const total = sorted.reduce((s, r) => s + value(r), 0);
  const fmt = (v: number) => (metric === 'cost' ? usd(v) : num(v));
  const labelled = sorted.length <= 16;
  return (
    <section className="panel">
      <div className="panel-head">
        <div>
          <h2>{metric === 'cost' ? 'Cost per day' : 'Calls per day'}</h2>
          <div className="sub">
            {metric === 'cost' ? 'What each day cost (cache hits are free)' : 'Paid calls (solid) and calls served from the cache (light)'} · {fmt(total)} in total
          </div>
        </div>
        <div role="group" aria-label="Chart metric" className="segmented">
          <button type="button" className={metric === 'cost' ? 'on' : ''} aria-pressed={metric === 'cost'} onClick={() => setMetric('cost')}>
            Cost
          </button>
          <button type="button" className={metric === 'calls' ? 'on' : ''} aria-pressed={metric === 'calls'} onClick={() => setMetric('calls')}>
            Calls
          </button>
        </div>
      </div>
      <div className="panel-body">
        <div className="day-chart">
          {sorted.map((r) => {
            const paid = r.totals.calls - r.totals.cacheHits;
            const pct = max > 0 ? (value(r) / max) * 100 : 0;
            return (
              <div key={r.key} className="day" tabIndex={0} aria-label={`${r.key}: ${usd(r.totals.costUsd)}, ${num(paid)} paid calls, ${num(r.totals.cacheHits)} from cache`}>
                <div className="day-tip" role="tooltip">
                  <strong>{r.key}</strong>
                  <span>Cost <b>{usd(r.totals.costUsd)}</b></span>
                  <span>Paid calls <b>{num(paid)}</b></span>
                  <span>From cache <b>{num(r.totals.cacheHits)}</b></span>
                  <span>Tokens <b>{short(r.totals.inputTokens)} in / {short(r.totals.outputTokens)} out</b></span>
                </div>
                {labelled && <span className="day-value">{metric === 'cost' ? usd(r.totals.costUsd) : short(r.totals.calls)}</span>}
                <div className="day-bar">
                  {metric === 'calls' && max > 0 && <span className="cached" style={{ height: `${(r.totals.cacheHits / max) * 100}%` }} />}
                  <span className="paid" style={{ height: `${metric === 'calls' && max > 0 ? (paid / max) * 100 : pct}%`, minHeight: value(r) > 0 ? 3 : 0 }} />
                </div>
                <small>{r.key.slice(5)}</small>
              </div>
            );
          })}
        </div>
      </div>
    </section>
  );
}

export function AiCostPage() {
  const [days, setDays] = useState(30);
  const usage = useAiUsage(days);
  const u = usage.data;
  return (
    <>
      <PageHeader title="AI cost" subtitle="Every model call is recorded: indexing, extraction, answers and judging. Cache hits are never billed.">
        <label className="inline">
          Period
          <select aria-label="Days" value={days} onChange={(e) => setDays(Number.parseInt(e.target.value, 10))}>
            {[1, 7, 30, 90].map((d) => (
              <option key={d} value={d}>
                Last {d} days
              </option>
            ))}
          </select>
        </label>
      </PageHeader>
      {usage.isLoading && <Loading />}
      {usage.isError && <ErrorBox error={usage.error} />}
      {u && (
        <>
          <AiSummaryCards u={u} />
          <DayChart rows={u.byDay} />
          <div className="two-tables">
            <UsageTable title="By purpose" rows={u.byPurpose} />
            <UsageTable title="By model" rows={u.byModel} mono />
          </div>
          <UsageTable title="By day" rows={[...u.byDay].sort((a, b) => b.key.localeCompare(a.key))} />
        </>
      )}
    </>
  );
}
