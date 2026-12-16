import type { AiUsageReport } from '../../domain/models';
import { Icon } from './common';

export const usd = (v: number) => `$${v.toFixed(v < 1 ? 4 : 2)}`;
const compact = new Intl.NumberFormat('en', { notation: 'compact', maximumFractionDigits: 1 });
/** 1.5M instead of 1,500,000, for table cells. */
export const short = (n: number) => compact.format(n);
export const num = (n: number) => n.toLocaleString();

/** What the cache saved: cached tokens priced at the average paid price (cache hits themselves are recorded at zero cost). */
export function savedEstimate(u: AiUsageReport): number {
  const paidTokens = u.real.inputTokens + u.real.outputTokens;
  const cachedTokens = u.cached.inputTokens + u.cached.outputTokens;
  return paidTokens > 0 ? (u.real.costUsd / paidTokens) * cachedTokens : 0;
}

/** The four headline numbers of AI usage, shared by the dashboard and the AI cost page. */
export function AiSummaryCards({ u }: { u: AiUsageReport }) {
  const ratio = u.total.calls > 0 ? u.total.cacheHits / u.total.calls : 0;
  const saved = savedEstimate(u);
  return (
    <div className="ai-cards">
      <div className="ai-card">
        <span className="stat-icon">
          <Icon name="coin" />
        </span>
        <div>
          <span className="ai-label">Total spent</span>
          <strong>{usd(u.real.costUsd)}</strong>
          <small>{num(u.real.calls)} paid calls</small>
        </div>
      </div>
      <div className="ai-card ai-card-ok">
        <span className="stat-icon">
          <Icon name="check" />
        </span>
        <div>
          <span className="ai-label">Saved by the cache</span>
          <strong>{saved > 0 ? `≈ ${usd(saved)}` : usd(0)}</strong>
          <small>{num(u.cached.calls)} calls served free (estimate)</small>
        </div>
      </div>
      <div className="ai-card">
        <span className="stat-icon">
          <Icon name="retry" />
        </span>
        <div>
          <span className="ai-label">Cache hit ratio</span>
          <strong>{(ratio * 100).toFixed(1)}%</strong>
          <div className="bar" role="progressbar" aria-valuenow={Math.round(ratio * 100)} aria-valuemin={0} aria-valuemax={100}>
            <span style={{ width: `${ratio * 100}%` }} />
          </div>
          <small>{num(u.total.calls)} calls in total</small>
        </div>
      </div>
      <div className="ai-card">
        <span className="stat-icon">
          <Icon name="queue" />
        </span>
        <div>
          <span className="ai-label">Tokens (paid calls)</span>
          <strong>{num(u.real.inputTokens + u.real.outputTokens)}</strong>
          <small>
            {num(u.real.inputTokens)} in · {num(u.real.outputTokens)} out
          </small>
        </div>
      </div>
    </div>
  );
}
