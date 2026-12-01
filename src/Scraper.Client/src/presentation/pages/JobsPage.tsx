import { useState, type FormEvent } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { useJobs, useSites } from '../../application/hooks';
import type { CrawlUrlStatus } from '../../domain/models';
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

export function JobsPage() {
  const [params, setParams] = useSearchParams();
  const site = params.get('site') ?? '';
  const status = (params.get('status') ?? '') as CrawlUrlStatus | '';
  const crawlId = params.get('crawl') ?? '';
  const q = params.get('q') ?? '';
  const page = Number.parseInt(params.get('page') ?? '1', 10) || 1;
  const [draft, setDraft] = useState(q);

  const sites = useSites();
  const jobs = useJobs({
    site: site || undefined,
    status: status || undefined,
    crawlId: crawlId || undefined,
    q: q || undefined,
    page,
    pageSize: 25,
  });

  function update(next: Record<string, string>) {
    const merged = new URLSearchParams(params);
    for (const [k, v] of Object.entries(next)) {
      if (v) merged.set(k, v);
      else merged.delete(k);
    }
    setParams(merged);
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    update({ q: draft.trim(), page: '' });
  }

  return (
    <>
      <PageHeader title="Jobs" subtitle="Every URL the crawler has been asked to fetch, with its status, attempts and errors." live />
      <Panel flush>
        <form className="toolbar" onSubmit={submit}>
          <label className="grow">
            URL contains
            <input type="search" value={draft} onChange={(e) => setDraft(e.target.value)} placeholder="Filter by URL…" />
          </label>
          <label>
            Status
            <select value={status} onChange={(e) => update({ status: e.target.value, page: '' })}>
              <option value="">Any</option>
              {STATUSES.map((s) => (
                <option key={s} value={s}>
                  {s}
                </option>
              ))}
            </select>
          </label>
          <label>
            Site
            <select value={site} onChange={(e) => update({ site: e.target.value, page: '' })}>
              <option value="">All sites</option>
              {sites.data?.map((s) => (
                <option key={s.key} value={s.key}>
                  {s.name}
                </option>
              ))}
            </select>
          </label>
          {crawlId && (
            <button type="button" onClick={() => update({ crawl: '', page: '' })}>
              Crawl {shortId(crawlId)} ✕
            </button>
          )}
          <button type="submit" className="primary">
            Apply
          </button>
        </form>
        {jobs.isLoading && <Loading />}
        {jobs.error ? <ErrorBox error={jobs.error} /> : null}
        {jobs.data && jobs.data.items.length === 0 && <Empty icon="queue">No jobs match these filters.</Empty>}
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
                    <th>Updated</th>
                    <th>Crawl</th>
                  </tr>
                </thead>
                <tbody>
                  {jobs.data.items.map((j) => (
                    <tr key={`${j.crawlId}-${j.url}`}>
                      <td>
                        {j.documentId ? (
                          <Link to={`/documents/${j.documentId}`} className="url">
                            {j.url}
                          </Link>
                        ) : (
                          <span className="url">{j.url}</span>
                        )}
                        <div className="muted" style={{ fontSize: '0.75rem' }}>
                          {j.site} · depth {j.depth}
                        </div>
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
                      <td>{formatDateTime(j.updatedAt)}</td>
                      <td>
                        <button type="button" className="link mono" onClick={() => update({ crawl: j.crawlId, page: '' })}>
                          {shortId(j.crawlId)}
                        </button>
                      </td>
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
