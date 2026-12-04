import { useState, type FormEvent } from 'react';
import { Link, useParams, useSearchParams } from 'react-router-dom';
import { useCrawlDetail, useJobs } from '../../application/hooks';
import type { Crawl, CrawlUrlStatus } from '../../domain/models';
import { Badge, Empty, ErrorBox, Loading, PageHeader, Pager, Panel } from '../components/common';
import { formatDateTime, shortId } from '../components/format';

const STATUSES: CrawlUrlStatus[] = ['Queued', 'Processing', 'Retrying', 'Succeeded', 'Failed', 'Dead', 'Skipped'];

function tone(status: CrawlUrlStatus) {
  switch (status) {
    case 'Succeeded':
      return 'ok';
    case 'Failed':
    case 'Dead':
      return 'bad';
    case 'Retrying':
      return 'warn';
    case 'Processing':
      return 'info';
    default:
      return 'neutral';
  }
}

function countFor(crawl: Crawl, status: CrawlUrlStatus): number {
  const c = crawl.counts;
  switch (status) {
    case 'Queued':
      return c.queued;
    case 'Processing':
      return c.processing;
    case 'Retrying':
      return c.retrying;
    case 'Succeeded':
      return c.succeeded;
    case 'Failed':
      return c.failed;
    case 'Dead':
      return c.dead;
    case 'Skipped':
      return c.skipped;
  }
}

/** One crawl in full: live counters and every job (URL) it has produced, whatever its status. */
export function CrawlPage() {
  const { id = '' } = useParams();
  const [params, setParams] = useSearchParams();
  const status = (params.get('status') ?? '') as CrawlUrlStatus | '';
  const q = params.get('q') ?? '';
  const [draft, setDraft] = useState(q);
  const page = Number.parseInt(params.get('page') ?? '1', 10) || 1;

  const detail = useCrawlDetail(id);
  const jobs = useJobs({ crawlId: id, status: status || undefined, q: q || undefined, page, pageSize: 50 });
  const crawl = detail.data?.crawl;

  function update(next: Record<string, string>) {
    const merged = new URLSearchParams(params);
    for (const [k, v] of Object.entries(next)) {
      if (v) merged.set(k, v);
      else merged.delete(k);
    }
    setParams(merged);
  }

  function search(e: FormEvent) {
    e.preventDefault();
    update({ q: draft.trim(), page: '' });
  }

  const finished = crawl ? (crawl.counts.finished ?? crawl.counts.succeeded + crawl.counts.failed + crawl.counts.dead + crawl.counts.skipped) : 0;
  const pct = crawl && crawl.counts.total > 0 ? Math.round((finished / crawl.counts.total) * 100) : 0;

  return (
    <>
      <PageHeader
        title={`Crawl ${shortId(id)}`}
        subtitle={crawl ? `${crawl.site} · ${crawl.mode} · started ${formatDateTime(crawl.startedAt)}` : 'Live log of this crawl.'}
        live
      >
        <Link to="/">← All crawls</Link>
      </PageHeader>

      {detail.error ? <ErrorBox error={detail.error} /> : null}
      {crawl && (
        <Panel>
          <div className="counts" style={{ marginBottom: '0.75rem' }}>
            <Badge tone={crawl.status === 'Running' ? 'info' : crawl.status === 'Completed' ? 'ok' : 'neutral'}>{crawl.status}</Badge>
            {crawl.limitReached && <Badge tone="warn">page limit reached</Badge>}
            <span className="chip">
              limit {crawl.maxPages} pages · depth {crawl.maxDepth}
            </span>
            <span className="chip">{crawl.finishedAt ? `finished ${formatDateTime(crawl.finishedAt)}` : 'still running'}</span>
            <span className="chip" title="New / changed / unchanged documents">
              +{crawl.counts.newPages} ~{crawl.counts.changedPages} ={crawl.counts.unchangedPages}
            </span>
          </div>
          <div className={`bar${pct === 100 ? ' done' : ''}`} role="progressbar" aria-valuenow={pct} aria-valuemin={0} aria-valuemax={100}>
            <span style={{ width: `${pct}%` }} />
          </div>
          <small>
            {finished}/{crawl.counts.total} finished · {pct}%
          </small>
        </Panel>
      )}

      <Panel title="Job log" subtitle="Every URL in this crawl: waiting, running, retrying, done, failed or dead. Refreshes automatically." flush>
        <form className="toolbar" onSubmit={search}>
          <label className="grow">
            URL contains
            <input type="search" value={draft} onChange={(e) => setDraft(e.target.value)} placeholder="Filter by URL…" />
          </label>
          <button type="submit" className="primary">
            Search
          </button>
        </form>
        <div className="toolbar">
          <div className="filter-chips" role="group" aria-label="Status filter">
            <button type="button" className={status === '' ? 'on' : undefined} onClick={() => update({ status: '', page: '' })}>
              All{crawl ? ` ${crawl.counts.total}` : ''}
            </button>
            {STATUSES.map((s) => (
              <button key={s} type="button" className={status === s ? 'on' : undefined} onClick={() => update({ status: s, page: '' })}>
                {s}
                {crawl ? ` ${countFor(crawl, s)}` : ''}
              </button>
            ))}
          </div>
        </div>
        {jobs.isLoading && <Loading />}
        {jobs.error ? <ErrorBox error={jobs.error} /> : null}
        {jobs.data && jobs.data.items.length === 0 && <Empty icon="queue">No jobs with this status.</Empty>}
        {jobs.data && jobs.data.items.length > 0 && (
          <>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>URL</th>
                    <th>Status</th>
                    <th>Outcome</th>
                    <th>Attempts</th>
                    <th>HTTP</th>
                    <th>Depth</th>
                    <th>Updated</th>
                  </tr>
                </thead>
                <tbody>
                  {jobs.data.items.map((j) => (
                    <tr key={j.url}>
                      <td>
                        {j.documentId ? (
                          <Link to={`/documents/${j.documentId}`} className="url">
                            {j.url}
                          </Link>
                        ) : (
                          <span className="url">{j.url}</span>
                        )}
                        {j.lastError && (
                          <div className="url" style={{ color: 'var(--bad)' }}>
                            {j.lastError}
                          </div>
                        )}
                      </td>
                      <td>
                        <Badge tone={tone(j.status)}>{j.status}</Badge>
                      </td>
                      <td>{j.outcome === 'None' ? '—' : j.outcome}</td>
                      <td>{j.attempts}</td>
                      <td>{j.httpStatus ?? '—'}</td>
                      <td>{j.depth}</td>
                      <td>{formatDateTime(j.updatedAt)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Pager data={jobs.data} onPage={(p) => update({ page: String(p) })} />
          </>
        )}
      </Panel>
    </>
  );
}
