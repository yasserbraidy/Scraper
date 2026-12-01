import { Link } from 'react-router-dom';
import { useState } from 'react';
import { useActivity } from '../../application/hooks';
import type { ActivityEvent } from '../../domain/models';
import { Empty, ErrorBox, Icon, Loading, PageHeader, Panel, type IconName } from '../components/common';
import { formatDateTime } from '../components/format';

const FILTERS: { label: string; types: string[] }[] = [
  { label: 'All', types: [] },
  { label: 'Crawls', types: ['crawl'] },
  { label: 'Job problems', types: ['job'] },
  { label: 'Page changes', types: ['page.changed', 'page.removed'] },
  { label: 'New pages', types: ['page.new'] },
];

const ICONS: Record<string, IconName> = {
  'crawl.started': 'play',
  'crawl.finished': 'check',
  'job.retry': 'retry',
  'job.dead': 'skull',
  'job.failed': 'alert',
  'job.requeued': 'retry',
  'page.new': 'docs',
  'page.changed': 'docs',
  'page.removed': 'alert',
};

function ago(iso: string): string {
  const seconds = Math.max(0, Math.round((Date.now() - new Date(iso).getTime()) / 1000));
  if (seconds < 60) return `${seconds}s ago`;
  if (seconds < 3600) return `${Math.floor(seconds / 60)}m ago`;
  if (seconds < 86400) return `${Math.floor(seconds / 3600)}h ago`;
  return formatDateTime(iso);
}

function Item({ e }: { e: ActivityEvent }) {
  return (
    <li>
      <span className={`tl-icon tl-${e.severity}`}>
        <Icon name={ICONS[e.type] ?? 'bolt'} />
      </span>
      <div>
        <div className="tl-title">
          {e.documentId ? <Link to={`/documents/${e.documentId}`}>{e.title}</Link> : e.title}
          {e.site && <span className="muted"> · {e.site}</span>}
        </div>
        {e.detail && <div className="tl-detail">{e.detail}</div>}
        {e.url && <div className="tl-detail url">{e.url}</div>}
      </div>
      <span className="tl-time" title={formatDateTime(e.time)}>
        {ago(e.time)}
      </span>
    </li>
  );
}

export function ActivityPage() {
  const [index, setIndex] = useState(0);
  const { data, error, isLoading } = useActivity(FILTERS[index].types);

  return (
    <>
      <PageHeader title="Activity" subtitle="What the system has been doing: crawls, retries, dead letters and page changes." live />
      <Panel flush>
        <div className="toolbar">
          <div className="filter-chips" role="group" aria-label="Event filter">
            {FILTERS.map((f, i) => (
              <button key={f.label} type="button" className={i === index ? 'on' : undefined} onClick={() => setIndex(i)}>
                {f.label}
              </button>
            ))}
          </div>
        </div>
        {isLoading && <Loading />}
        {error ? <ErrorBox error={error} /> : null}
        {data && data.length === 0 && <Empty icon="bolt">No activity yet.</Empty>}
        {data && data.length > 0 && (
          <ul className="timeline">
            {data.map((e, i) => (
              <Item key={`${e.type}-${e.time}-${e.url ?? e.crawlId ?? ''}-${i}`} e={e} />
            ))}
          </ul>
        )}
      </Panel>
    </>
  );
}
