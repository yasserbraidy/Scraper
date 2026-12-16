import { useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useAuth } from '../../application/auth';
import {
  useAiUsage,
  useCrawlDetail,
  useCrawls,
  useDeadLetters,
  useHealth,
  useQueueHistory,
  useThroughput,
  useRetryDeadLetter,
  useSites,
  useStartCrawl,
} from '../../application/hooks';
import { isAdmin } from '../../domain/roles';
import type { Crawl, CrawlMode } from '../../domain/models';
import { Badge, Empty, ErrorBox, Icon, Loading, PageHeader, Panel, type IconName } from '../components/common';
import { AiSummaryCards } from '../components/aiStats';
import { Legend, Lines, StackedBars, type Series } from '../components/charts';
import { formatDateTime, shortId } from '../components/format';

export function DashboardPage() {
  const { user } = useAuth();
  const admin = isAdmin(user);
  const navigate = useNavigate();
  const crawls = useCrawls();
  const latest = crawls.data?.items[0]?.id ?? null;

  return (
    <>
      <PageHeader title="Dashboard" subtitle="Crawl progress, queue and workers, refreshed automatically." live />
      {admin && <StartCrawlForm onStarted={(id, count) => count === 1 && navigate(`/crawls/${id}`)} />}
      <SystemPanel />
      <AiUsageRow />
      <ChartsRow />
      <CrawlsPanel />
      <CrawlErrors crawlId={latest} />
      {admin && <DeadLetterPanel />}
    </>
  );
}

/** AI spend at a glance (last 30 days); the AI cost page has the breakdown. */
function AiUsageRow() {
  const usage = useAiUsage(30);
  if (!usage.data) return null;
  return (
    <section className="ai-row" aria-label="AI usage">
      <div className="ai-row-head">
        <h2>AI usage · last 30 days</h2>
        <Link to="/ai-cost">Details →</Link>
      </div>
      <AiSummaryCards u={usage.data} />
    </section>
  );
}

function SystemPanel() {
  const { data, error, isLoading } = useHealth();
  if (isLoading) return <Loading />;
  if (error || !data) return <ErrorBox error={error} />;
  const healthy = data.status === 'Healthy' || data.status === 'ok';
  return (
    <>
      <div className="stats">
        <Stat icon="queue" label="Queue ready" value={data.queue.ready} />
        <Stat icon="retry" label="Retrying" value={data.queue.retrying} tone={data.queue.retrying > 0 ? 'warn' : undefined} />
        <Stat icon="skull" label="Dead-lettered" value={data.queue.deadLettered} tone={data.queue.deadLettered > 0 ? 'bad' : undefined} />
        <Stat icon="worker" label="Active workers" value={data.activeWorkerCount} tone={data.activeWorkerCount > 0 ? 'ok' : 'bad'} />
      </div>
      <Panel
        title="Workers"
        subtitle={`${data.queue.total} jobs in the queue`}
        flush
        actions={
          <span className="deps" style={{ padding: 0 }}>
            <Badge tone={healthy ? 'ok' : 'warn'}>{data.status}</Badge>
            {Object.entries(data.dependencies).map(([name, ok]) => (
              <Badge key={name} tone={ok ? 'ok' : 'bad'}>
                {name}
              </Badge>
            ))}
          </span>
        }
      >
        {data.workers.length === 0 ? (
          <Empty icon="worker">No workers are reporting.</Empty>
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
                    <td className="mono">{w.id}</td>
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
      </Panel>
    </>
  );
}

/** Seconds as a short span, e.g. 45 s or 2 min. */
function ago(seconds: number): string {
  return seconds < 90 ? `${seconds} s` : `${Math.round(seconds / 60)} min`;
}

function ChartsRow() {
  const throughput = useThroughput(30, 60);
  const health = useHealth();
  const history = useQueueHistory(health.data);
  const t = throughput.data;
  const latest = history[history.length - 1];
  const queueSeries: Series[] = [
    { name: 'Ready', tone: 'accent', value: latest?.ready },
    { name: 'Retrying', tone: 'warn', value: latest?.retrying },
    { name: 'Workers', tone: 'ok', value: latest?.workers },
  ];
  return (
    <div className="charts">
      <Panel
        title="Throughput"
        subtitle={t ? `${t.pagesPerMinute} pages in the last minute · ${t.totalFinished} finished in ${t.windowMinutes} min` : 'Finished jobs per minute'}
        actions={<Legend series={[{ name: 'Succeeded', tone: 'ok' }, { name: 'Failed', tone: 'bad' }, { name: 'Retried', tone: 'warn' }]} />}
      >
        {!t ? (
          <Loading />
        ) : (
          <StackedBars
            data={t.points.map((p) => ({ values: [p.succeeded, p.failed, p.retried] }))}
            series={[{ name: 'Succeeded', tone: 'ok' }, { name: 'Failed', tone: 'bad' }, { name: 'Retried', tone: 'warn' }]}
            caption={[`${t.windowMinutes} min ago`, 'now']}
          />
        )}
      </Panel>
      <Panel
        title="Queue and workers"
        subtitle="A new reading every 3 seconds while this page is open; the scale on the left is jobs (or workers)"
        actions={<Legend series={queueSeries} />}
      >
        <Lines
          data={history.map((s) => [s.ready, s.retrying, s.workers])}
          series={queueSeries}
          caption={[history.length > 1 ? `${ago(history.length * 3)} ago` : 'collecting…', 'now']}
        />
      </Panel>
    </div>
  );
}

function Stat({ icon, label, value, tone }: { icon: IconName; label: string; value: number; tone?: 'ok' | 'warn' | 'bad' }) {
  return (
    <div className={`stat${tone ? ` stat-${tone}` : ''}`}>
      <span className="stat-icon">
        <Icon name={icon} />
      </span>
      <span>
        <span className="stat-value">{value}</span>
        <span className="stat-label">{label}</span>
      </span>
    </div>
  );
}

function StartCrawlForm({ onStarted }: { onStarted: (id: string, count: number) => void }) {
  const sites = useSites();
  const start = useStartCrawl();
  // null = nothing picked yet, which means every site is selected.
  const [picked, setPicked] = useState<string[] | null>(null);
  const [mode, setMode] = useState<CrawlMode>('Full');
  const [maxPages, setMaxPages] = useState('100');

  const all = sites.data?.map((s) => s.key) ?? [];
  const keys = picked ?? all;

  function toggle(key: string) {
    setPicked(keys.includes(key) ? keys.filter((k) => k !== key) : all.filter((k) => k === key || keys.includes(k)));
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    if (keys.length === 0) return;
    const pages = Number.parseInt(maxPages, 10);
    const limit = Number.isFinite(pages) && pages > 0 ? pages : undefined;
    start.mutate(
      keys.map((key) => ({ site: key, mode, maxPages: limit })),
      { onSuccess: (crawls) => onStarted(crawls[0].id, crawls.length) },
    );
  }

  return (
    <Panel title="Start a crawl" subtitle="Pick any sites; each one gets its own crawl and they run side by side. Full re-reads everything; incremental only versions pages that changed.">
      <form className="inline-form" onSubmit={submit}>
        <div>
          <span className="field-label">Sites</span>
          <div className="filter-chips" role="group" aria-label="Sites to crawl">
            {sites.data?.map((s) => (
              <button key={s.key} type="button" className={keys.includes(s.key) ? 'on' : undefined} aria-pressed={keys.includes(s.key)} onClick={() => toggle(s.key)}>
                {s.name} ({s.fetchMode})
              </button>
            ))}
            <button type="button" onClick={() => setPicked(all)}>
              Select all
            </button>
            <button type="button" onClick={() => setPicked([])}>
              Clear
            </button>
          </div>
        </div>
        <label>
          Mode
          <select value={mode} onChange={(e) => setMode(e.target.value as CrawlMode)}>
            <option value="Full">Full</option>
            <option value="Incremental">Incremental</option>
          </select>
        </label>
        <label>
          Max pages per site
          <select value={maxPages} onChange={(e) => setMaxPages(e.target.value)}>
            {[25, 50, 100, 250, 500, 1000].map((n) => (
              <option key={n} value={String(n)}>
                {n}
              </option>
            ))}
            <option value="">Site limit</option>
          </select>
        </label>
        <button type="submit" className="primary" disabled={start.isPending || keys.length === 0}>
          <Icon name="play" />
          {start.isPending ? 'Starting…' : keys.length === 1 ? 'Start 1 crawl' : `Start ${keys.length} crawls`}
        </button>
      </form>
      {sites.error ? <ErrorBox error={sites.error} /> : null}
      {start.error ? <ErrorBox error={start.error} /> : null}
    </Panel>
  );
}

function crawlTone(status: Crawl['status']) {
  return status === 'Running' ? 'info' : status === 'Completed' ? 'ok' : 'neutral';
}

function CrawlsPanel() {
  const navigate = useNavigate();
  const { data, error, isLoading } = useCrawls();
  return (
    <Panel title="Crawls" subtitle="Click a crawl to open its full job log." flush>
      {isLoading && <Loading />}
      {error ? <ErrorBox error={error} /> : null}
      {data && data.items.length === 0 && <Empty icon="play">No crawls yet.</Empty>}
      {data && data.items.length > 0 && (
        <div className="table-wrap">
          <table className="clickable">
            <thead>
              <tr>
                <th>Crawl</th>
                <th>Site</th>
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
                  <tr key={c.id} onClick={() => navigate(`/crawls/${c.id}`)}>
                    <td>
                      <Link to={`/crawls/${c.id}`} className="link mono" onClick={(e) => e.stopPropagation()}>
                        {shortId(c.id)}
                      </Link>
                      <div className="muted" style={{ fontSize: '0.75rem' }}>
                        {c.mode}
                      </div>
                    </td>
                    <td>{c.site}</td>
                    <td>
                      <Badge tone={crawlTone(c.status)}>{c.status}</Badge>
                      {c.limitReached && <Badge tone="warn">limit</Badge>}
                    </td>
                    <td className="progress">
                      <div className={`bar${pct === 100 ? ' done' : ''}`} role="progressbar" aria-valuenow={pct} aria-valuemin={0} aria-valuemax={100}>
                        <span style={{ width: `${pct}%` }} />
                      </div>
                      <small>
                        {finished}/{c.counts.total} · {pct}%
                      </small>
                    </td>
                    <td>
                      <div className="counts">
                        <span className="chip" title="Queued">
                          queued {c.counts.queued}
                        </span>
                        <span className="chip" title="Processing">
                          running {c.counts.processing}
                        </span>
                        {c.counts.retrying > 0 && <span className="chip">retry {c.counts.retrying}</span>}
                        <span className="chip ok" title="Succeeded">
                          ok {c.counts.succeeded}
                        </span>
                        {(c.counts.failed > 0 || c.counts.dead > 0) && (
                          <span className="chip bad" title="Failed / dead-lettered">
                            failed {c.counts.failed + c.counts.dead}
                          </span>
                        )}
                        <span className="chip" title="New / changed / unchanged">
                          +{c.counts.newPages} ~{c.counts.changedPages} ={c.counts.unchangedPages}
                        </span>
                      </div>
                    </td>
                    <td>{formatDateTime(c.startedAt)}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </Panel>
  );
}

function CrawlErrors({ crawlId }: { crawlId: string | null }) {
  const { data, error, isLoading } = useCrawlDetail(crawlId);
  if (!crawlId) return null;
  return (
    <Panel title={`Errors in the latest crawl (${shortId(crawlId)})`} flush>
      {isLoading && <Loading />}
      {error ? <ErrorBox error={error} /> : null}
      {data && data.errors.length === 0 && <Empty icon="check">No errors recorded.</Empty>}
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
    </Panel>
  );
}

function DeadLetterPanel() {
  const { data, error, isLoading } = useDeadLetters(true);
  const retry = useRetryDeadLetter();
  return (
    <Panel title="Dead-letter queue" subtitle="Jobs that exhausted their retries. Admins can re-queue them." flush>
      {isLoading && <Loading />}
      {error ? <ErrorBox error={error} /> : null}
      {retry.error ? <ErrorBox error={retry.error} /> : null}
      {data && data.items.length === 0 && <Empty icon="check">No failed jobs.</Empty>}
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
                      className="small"
                      disabled={d.status !== 'Dead' || (retry.isPending && retry.variables === d.id)}
                      onClick={() => retry.mutate(d.id)}
                    >
                      <Icon name="retry" />
                      Retry
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Panel>
  );
}
