import { useState, type FormEvent } from 'react';
import { useAuth } from '../../application/auth';
import {
  useCrawlDetail,
  useCrawls,
  useDeadLetters,
  useHealth,
  useRetryDeadLetter,
  useSites,
  useStartCrawl,
} from '../../application/hooks';
import { isAdmin } from '../../domain/roles';
import type { Crawl, CrawlMode } from '../../domain/models';
import { Badge, Empty, ErrorBox, Loading } from '../components/common';
import { formatDateTime, shortId } from '../components/format';

export function DashboardPage() {
  const { user } = useAuth();
  const admin = isAdmin(user);
  const [selected, setSelected] = useState<string | null>(null);

  return (
    <>
      <h1>Dashboard</h1>
      <SystemPanel />
      {admin && <StartCrawlForm onStarted={setSelected} />}
      <CrawlsPanel selected={selected} onSelect={setSelected} />
      <CrawlErrors crawlId={selected} />
      {admin && <DeadLetterPanel />}
    </>
  );
}

function SystemPanel() {
  const { data, error, isLoading } = useHealth();
  if (isLoading) return <Loading />;
  if (error || !data) return <ErrorBox error={error} />;
  return (
    <section>
      <h2>System</h2>
      <div className="stats">
        <Stat label="Queue ready" value={data.queue.ready} />
        <Stat label="Retrying" value={data.queue.retrying} />
        <Stat label="Dead-lettered" value={data.queue.deadLettered} tone={data.queue.deadLettered > 0 ? 'bad' : undefined} />
        <Stat label="Queue total" value={data.queue.total} />
        <Stat label="Active workers" value={data.activeWorkerCount} />
      </div>
      <p className="deps">
        <Badge tone={data.status === 'Healthy' || data.status === 'ok' ? 'ok' : 'warn'}>{data.status}</Badge>
        {Object.entries(data.dependencies).map(([name, ok]) => (
          <Badge key={name} tone={ok ? 'ok' : 'bad'}>
            {name}: {ok ? 'up' : 'down'}
          </Badge>
        ))}
      </p>
      {data.workers.length === 0 ? (
        <Empty>No workers are reporting.</Empty>
      ) : (
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Worker</th>
                <th>Host</th>
                <th>Concurrency</th>
                <th>Jobs processed</th>
                <th>Last seen</th>
              </tr>
            </thead>
            <tbody>
              {data.workers.map((w) => (
                <tr key={w.id}>
                  <td>{w.id}</td>
                  <td>{w.host}</td>
                  <td>{w.concurrency}</td>
                  <td>{w.jobsProcessed}</td>
                  <td>{formatDateTime(w.lastSeen)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

function Stat({ label, value, tone }: { label: string; value: number; tone?: 'bad' }) {
  return (
    <div className={`stat${tone ? ` stat-${tone}` : ''}`}>
      <span className="stat-value">{value}</span>
      <span className="stat-label">{label}</span>
    </div>
  );
}

function StartCrawlForm({ onStarted }: { onStarted: (id: string) => void }) {
  const sites = useSites();
  const start = useStartCrawl();
  const [site, setSite] = useState('');
  const [mode, setMode] = useState<CrawlMode>('Full');
  const [maxPages, setMaxPages] = useState('');

  const chosen = site || sites.data?.[0]?.key || '';

  function submit(e: FormEvent) {
    e.preventDefault();
    if (!chosen) return;
    const pages = Number.parseInt(maxPages, 10);
    start.mutate(
      { site: chosen, mode, maxPages: Number.isFinite(pages) && pages > 0 ? pages : undefined },
      { onSuccess: (crawl) => onStarted(crawl.id) },
    );
  }

  return (
    <section>
      <h2>Start a crawl</h2>
      <form className="inline-form" onSubmit={submit}>
        <label>
          Site
          <select value={chosen} onChange={(e) => setSite(e.target.value)} disabled={!sites.data}>
            {sites.data?.map((s) => (
              <option key={s.key} value={s.key}>
                {s.name} ({s.fetchMode})
              </option>
            ))}
          </select>
        </label>
        <label>
          Mode
          <select value={mode} onChange={(e) => setMode(e.target.value as CrawlMode)}>
            <option value="Full">Full</option>
            <option value="Incremental">Incremental</option>
          </select>
        </label>
        <label>
          Max pages (optional)
          <input type="number" min={1} value={maxPages} onChange={(e) => setMaxPages(e.target.value)} />
        </label>
        <button type="submit" className="primary" disabled={start.isPending || !chosen}>
          {start.isPending ? 'Starting…' : 'Start crawl'}
        </button>
      </form>
      {sites.error ? <ErrorBox error={sites.error} /> : null}
      {start.error ? <ErrorBox error={start.error} /> : null}
    </section>
  );
}

function crawlTone(status: Crawl['status']) {
  return status === 'Running' ? 'info' : status === 'Completed' ? 'ok' : 'neutral';
}

function CrawlsPanel({ selected, onSelect }: { selected: string | null; onSelect: (id: string) => void }) {
  const { data, error, isLoading } = useCrawls();
  return (
    <section>
      <h2>Crawls</h2>
      {isLoading && <Loading />}
      {error ? <ErrorBox error={error} /> : null}
      {data && data.items.length === 0 && <Empty>No crawls yet.</Empty>}
      {data && data.items.length > 0 && (
        <div className="table-wrap">
          <table className="clickable">
            <thead>
              <tr>
                <th>Crawl</th>
                <th>Site</th>
                <th>Mode</th>
                <th>Status</th>
                <th>Progress</th>
                <th>Counts</th>
                <th>Started</th>
              </tr>
            </thead>
            <tbody>
              {data.items.map((c) => {
                const finished = c.counts.finished ?? c.counts.succeeded + c.counts.failed + c.counts.dead + c.counts.skipped;
                const pct = c.counts.total > 0 ? Math.round((finished / c.counts.total) * 100) : 0;
                return (
                  <tr
                    key={c.id}
                    className={c.id === selected ? 'selected' : undefined}
                    onClick={() => onSelect(c.id)}
                  >
                    <td>
                      <button type="button" className="link" onClick={() => onSelect(c.id)}>
                        {shortId(c.id)}
                      </button>
                    </td>
                    <td>{c.site}</td>
                    <td>{c.mode}</td>
                    <td>
                      <Badge tone={crawlTone(c.status)}>{c.status}</Badge>
                      {c.limitReached && <Badge tone="warn">limit</Badge>}
                    </td>
                    <td className="progress-cell">
                      <progress value={finished} max={Math.max(c.counts.total, 1)} aria-label="Crawl progress" />
                      <small>
                        {finished}/{c.counts.total} ({pct}%)
                      </small>
                    </td>
                    <td className="counts">
                      <span title="Queued">Q {c.counts.queued}</span>
                      <span title="Processing">P {c.counts.processing}</span>
                      <span title="Retrying">R {c.counts.retrying}</span>
                      <span title="Succeeded">✓ {c.counts.succeeded}</span>
                      <span title="Failed">✗ {c.counts.failed}</span>
                      <span title="Dead-lettered">☠ {c.counts.dead}</span>
                      <span title="New / changed / unchanged">
                        +{c.counts.newPages} ~{c.counts.changedPages} ={c.counts.unchangedPages}
                      </span>
                    </td>
                    <td>{formatDateTime(c.startedAt)}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

function CrawlErrors({ crawlId }: { crawlId: string | null }) {
  const { data, error, isLoading } = useCrawlDetail(crawlId);
  if (!crawlId) return null;
  return (
    <section>
      <h2>Errors for crawl {shortId(crawlId)}</h2>
      {isLoading && <Loading />}
      {error ? <ErrorBox error={error} /> : null}
      {data && data.errors.length === 0 && <Empty>No errors recorded.</Empty>}
      {data && data.errors.length > 0 && (
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>URL</th>
                <th>Status</th>
                <th>HTTP</th>
                <th>Attempts</th>
                <th>Error</th>
                <th>Updated</th>
              </tr>
            </thead>
            <tbody>
              {data.errors.map((e) => (
                <tr key={e.url}>
                  <td className="url">{e.url}</td>
                  <td>
                    <Badge tone={e.status === 'Dead' || e.status === 'Failed' ? 'bad' : 'warn'}>{e.status}</Badge>
                  </td>
                  <td>{e.httpStatus ?? '—'}</td>
                  <td>{e.attempts}</td>
                  <td>{e.error ?? '—'}</td>
                  <td>{formatDateTime(e.updatedAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

function DeadLetterPanel() {
  const { data, error, isLoading } = useDeadLetters(true);
  const retry = useRetryDeadLetter();
  return (
    <section>
      <h2>Dead-letter queue</h2>
      {isLoading && <Loading />}
      {error ? <ErrorBox error={error} /> : null}
      {retry.error ? <ErrorBox error={retry.error} /> : null}
      {data && data.items.length === 0 && <Empty>No failed jobs.</Empty>}
      {data && data.items.length > 0 && (
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>URL</th>
                <th>Site</th>
                <th>Attempts</th>
                <th>Last error</th>
                <th>Status</th>
                <th>Failed at</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {data.items.map((d) => (
                <tr key={d.id}>
                  <td className="url">{d.url}</td>
                  <td>{d.site}</td>
                  <td>{d.attempts}</td>
                  <td>{d.lastError}</td>
                  <td>
                    <Badge tone={d.status === 'Dead' ? 'bad' : 'ok'}>{d.status}</Badge>
                  </td>
                  <td>{formatDateTime(d.failedAt)}</td>
                  <td>
                    <button
                      type="button"
                      disabled={d.status !== 'Dead' || (retry.isPending && retry.variables === d.id)}
                      onClick={() => retry.mutate(d.id)}
                    >
                      Retry
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
