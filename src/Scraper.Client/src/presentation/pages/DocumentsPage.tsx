import { Link, useSearchParams } from 'react-router-dom';
import { useDocuments, useSites } from '../../application/hooks';
import type { PageStatus } from '../../domain/models';
import { Badge, Empty, ErrorBox, Loading, PageHeader, Pager, Panel } from '../components/common';
import { formatDateTime } from '../components/format';

export function DocumentsPage() {
  const [params, setParams] = useSearchParams();
  const site = params.get('site') ?? '';
  const status = (params.get('status') ?? '') as PageStatus | '';
  const page = Number.parseInt(params.get('page') ?? '1', 10) || 1;

  const sites = useSites();
  const docs = useDocuments({ site: site || undefined, status: status || undefined, page, pageSize: 20 });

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
      <PageHeader title="Documents" subtitle="Every cleaned page, with its current version and status.">
        <div className="inline-form">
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
          <label>
            Status
            <select value={status} onChange={(e) => update({ status: e.target.value, page: '' })}>
              <option value="">Any</option>
              <option value="Active">Active</option>
              <option value="Removed">Removed</option>
            </select>
          </label>
        </div>
      </PageHeader>

      <Panel flush>
        {docs.isLoading && <Loading />}
        {docs.error ? <ErrorBox error={docs.error} /> : null}
        {docs.data && docs.data.items.length === 0 && <Empty icon="docs">No documents found.</Empty>}
        {docs.data && docs.data.items.length > 0 && (
          <>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Title</th>
                    <th>Site</th>
                    <th>Status</th>
                    <th>Version</th>
                    <th>Crawled</th>
                  </tr>
                </thead>
                <tbody>
                  {docs.data.items.map((d) => (
                    <tr key={d.id}>
                      <td>
                        <Link to={`/documents/${d.id}`} style={{ fontWeight: 600 }}>
                          {d.title || d.url}
                        </Link>
                        <div className="url muted">{d.url}</div>
                      </td>
                      <td>{d.site}</td>
                      <td>
                        <Badge tone={d.status === 'Active' ? 'ok' : 'bad'}>{d.status}</Badge>
                      </td>
                      <td>
                        <Badge tone="neutral" plain>
                          v{d.version}
                        </Badge>
                      </td>
                      <td>{formatDateTime(d.crawledAt)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Pager data={docs.data} onPage={(p) => update({ page: String(p) })} />
          </>
        )}
      </Panel>
    </>
  );
}
