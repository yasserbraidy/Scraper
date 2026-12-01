import { Link, useSearchParams } from 'react-router-dom';
import { useChanges, useSites } from '../../application/hooks';
import type { ChangeKind } from '../../domain/models';
import { Badge, Empty, ErrorBox, Icon, Loading, PageHeader, Pager, Panel } from '../components/common';
import { formatDateTime } from '../components/format';

const KINDS: { kind: ChangeKind; label: string }[] = [
  { kind: 'Changed', label: 'Changed' },
  { kind: 'New', label: 'New' },
  { kind: 'Removed', label: 'Removed' },
];

export function ChangesPage() {
  const [params, setParams] = useSearchParams();
  const kind = (params.get('kind') ?? 'Changed') as ChangeKind;
  const site = params.get('site') ?? '';
  const page = Number.parseInt(params.get('page') ?? '1', 10) || 1;

  const sites = useSites();
  const changes = useChanges(kind, site || undefined, page);

  function update(next: Record<string, string>) {
    const merged = new URLSearchParams(params);
    for (const [k, v] of Object.entries(next)) {
      if (v) merged.set(k, v);
      else merged.delete(k);
    }
    setParams(merged);
  }

  return (
    <>
      <PageHeader title="Changes" subtitle="Documents that changed between crawls, appeared for the first time, or disappeared.">
        <div className="tabs" role="tablist">
          {KINDS.map((k) => (
            <button key={k.kind} type="button" role="tab" aria-selected={kind === k.kind} className={kind === k.kind ? 'on' : undefined} onClick={() => update({ kind: k.kind, page: '' })}>
              {k.label}
            </button>
          ))}
        </div>
      </PageHeader>
      <Panel flush>
        <div className="toolbar">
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
        </div>
        {changes.isLoading && <Loading />}
        {changes.error ? <ErrorBox error={changes.error} /> : null}
        {changes.data && changes.data.items.length === 0 && (
          <Empty icon="docs">
            {kind === 'Changed' ? 'No page has changed yet. Run an incremental crawl after a page was edited.' : `No ${kind.toLowerCase()} pages.`}
          </Empty>
        )}
        {changes.data && changes.data.items.length > 0 && (
          <>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Document</th>
                    <th>Site</th>
                    <th>Change</th>
                    <th>When</th>
                    <th />
                  </tr>
                </thead>
                <tbody>
                  {changes.data.items.map((c) => (
                    <tr key={`${c.documentId}-${c.versionNo}-${c.kind}`}>
                      <td>
                        <Link to={`/documents/${c.documentId}`} style={{ fontWeight: 600 }}>
                          {c.title || c.url}
                        </Link>
                        <div className="url muted">{c.url}</div>
                      </td>
                      <td>{c.site}</td>
                      <td>
                        {c.kind === 'Changed' && <Badge tone="ok">v{c.previousVersionNo} → v{c.versionNo}</Badge>}
                        {c.kind === 'New' && <Badge tone="info">first seen</Badge>}
                        {c.kind === 'Removed' && <Badge tone="bad">removed</Badge>}
                      </td>
                      <td>{formatDateTime(c.at)}</td>
                      <td>
                        {c.kind === 'Changed' && (
                          <Link to={`/documents/${c.documentId}?diff=${c.versionNo}`} className="chip" style={{ textDecoration: 'none' }}>
                            <Icon name="docs" /> View diff
                          </Link>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Pager data={changes.data} onPage={(p) => update({ page: String(p) })} />
          </>
        )}
      </Panel>
    </>
  );
}
