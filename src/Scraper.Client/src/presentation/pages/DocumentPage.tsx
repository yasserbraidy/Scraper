import { useState } from 'react';
import { Link, useParams, useSearchParams } from 'react-router-dom';
import {
  useDocument,
  useDocumentLinks,
  useDocumentVersion,
  useDocumentVersions,
  useRawPage,
} from '../../application/hooks';
import { Badge, Empty, ErrorBox, Icon, Loading, Panel } from '../components/common';
import { DiffPanel } from '../components/DiffPanel';
import { ContentBlocks } from '../components/ContentBlocks';
import { formatDateTime, shortHash } from '../components/format';

export function DocumentPage() {
  const { id = '' } = useParams();
  const [searchParams] = useSearchParams();
  const diffTo = Number.parseInt(searchParams.get('diff') ?? '', 10) || undefined;
  const doc = useDocument(id);
  const versions = useDocumentVersions(id);
  const [selected, setSelected] = useState<number | null>(null);
  const [showRaw, setShowRaw] = useState(false);

  const current = doc.data?.version ?? null;
  const viewing = selected !== null && selected !== current ? selected : null;
  const historical = useDocumentVersion(id, viewing);

  if (doc.isLoading) return <Loading />;
  if (doc.error || !doc.data) return <ErrorBox error={doc.error} />;
  const d = doc.data;

  const blocks = viewing !== null ? historical.data?.blocks : d.blocks;
  const fields = viewing !== null ? (historical.data?.fields ?? {}) : d.fields;
  const title = viewing !== null ? (historical.data?.title ?? d.title) : d.title;

  return (
    <article>
      <Link to="/documents" className="crumbs">
        <Icon name="arrow" /> Documents
      </Link>
      <div className="doc-head">
      <h1>{title || d.url}</h1>
      <p className="meta">
        <Badge tone="neutral">{d.site}</Badge>{' '}
        <Badge tone={d.status === 'Active' ? 'ok' : 'bad'}>{d.status}</Badge>{' '}
        <Badge tone="info">
          v{viewing ?? d.version} of {d.versionCount}
        </Badge>{' '}
        <a href={d.url} target="_blank" rel="noreferrer noopener" className="url">
          {d.url}
        </a>
      </p>
      <p className="muted" style={{ marginBottom: 0 }}>
        Crawled {formatDateTime(d.crawledAt)} · first seen {formatDateTime(d.firstSeenAt)} · last seen{' '}
        {formatDateTime(d.lastSeenAt)}
        {d.removedAt ? ` · removed ${formatDateTime(d.removedAt)}` : ''} · hash {shortHash(d.contentHash)}
      </p>
      </div>
      {viewing !== null && (
        <p className="alert alert-info">
          Viewing historical version {viewing}.{' '}
          <button type="button" className="link" onClick={() => setSelected(null)}>
            Back to current (v{d.version})
          </button>
        </p>
      )}

      <div className="doc-layout">
        <section className="panel">
          {Object.keys(fields).length > 0 && (
            <dl className="fields">
              {Object.entries(fields).map(([k, v]) => (
                <div key={k}>
                  <dt>{k}</dt>
                  <dd>{v}</dd>
                </div>
              ))}
            </dl>
          )}
          {viewing !== null && historical.isLoading ? <Loading /> : <ContentBlocks blocks={blocks ?? []} />}
          {historical.error ? <ErrorBox error={historical.error} /> : null}
        </section>

        <aside className="panel">
          <div className="panel-head">
            <h2>Version history</h2>
          </div>
          {versions.isLoading && <Loading />}
          {versions.error ? <ErrorBox error={versions.error} /> : null}
          <ul className="versions">
            {versions.data
              ?.slice()
              .sort((a, b) => b.versionNo - a.versionNo)
              .map((v) => (
                <li key={v.versionNo} className={(viewing ?? d.version) === v.versionNo ? 'active' : undefined}>
                  <button type="button" className="link" onClick={() => setSelected(v.versionNo)}>
                    v{v.versionNo}
                    {v.isCurrent ? ' (current)' : ''}
                  </button>
                  <small>
                    {formatDateTime(v.crawledAt)} · {shortHash(v.contentHash)}
                  </small>
                </li>
              ))}
          </ul>
        </aside>
      </div>

      {versions.data && versions.data.length > 1 && <DiffPanel id={id} versions={versions.data} initialTo={diffTo} />}

      <LinksSection id={id} />

      <Panel>
        <button type="button" onClick={() => setShowRaw((s) => !s)} aria-expanded={showRaw}>
          {showRaw ? 'Hide' : 'Show'} raw HTML and fetch details
        </button>
        {showRaw && <RawSection id={id} />}
      </Panel>
    </article>
  );
}

function LinksSection({ id }: { id: string }) {
  const links = useDocumentLinks(id);
  if (links.isLoading) return <Loading />;
  if (links.error || !links.data) return <ErrorBox error={links.error} />;
  const { outgoing, incoming } = links.data;
  return (
    <Panel title="Links">
      <div className="two-col">
        <div>
          <h3>Outgoing ({outgoing.length})</h3>
          {outgoing.length === 0 ? (
            <Empty>No outgoing links.</Empty>
          ) : (
            <ul className="links">
              {outgoing.map((l, i) => (
                <li key={`${l.targetUrl}-${i}`}>
                  {l.targetDocumentId ? (
                    <Link to={`/documents/${l.targetDocumentId}`}>{l.targetTitle || l.text || l.targetUrl}</Link>
                  ) : (
                    <a href={l.targetUrl} target="_blank" rel="noreferrer noopener">
                      {l.text || l.targetUrl}
                    </a>
                  )}
                  <div className="url muted">{l.targetUrl}</div>
                </li>
              ))}
            </ul>
          )}
        </div>
        <div>
          <h3>Incoming ({incoming.length})</h3>
          {incoming.length === 0 ? (
            <Empty>No pages link here.</Empty>
          ) : (
            <ul className="links">
              {incoming.map((l, i) => (
                <li key={`${l.sourceDocumentId}-${i}`}>
                  <Link to={`/documents/${l.sourceDocumentId}`}>{l.sourceTitle || l.sourceUrl}</Link>
                  {l.text && <span className="muted"> — “{l.text}”</span>}
                  <div className="url muted">{l.sourceUrl}</div>
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </Panel>
  );
}

function RawSection({ id }: { id: string }) {
  const raw = useRawPage(id, true);
  if (raw.isLoading) return <Loading />;
  if (raw.error || !raw.data) return <ErrorBox error={raw.error} />;
  const r = raw.data;
  return (
    <div>
      <dl className="fields">
        <div>
          <dt>HTTP status</dt>
          <dd>{r.statusCode}</dd>
        </div>
        <div>
          <dt>Content type</dt>
          <dd>{r.contentType ?? '—'}</dd>
        </div>
        <div>
          <dt>ETag</dt>
          <dd>{r.eTag ?? '—'}</dd>
        </div>
        <div>
          <dt>Last-Modified</dt>
          <dd>{r.lastModified ?? '—'}</dd>
        </div>
        <div>
          <dt>Fetched</dt>
          <dd>{formatDateTime(r.fetchedAt)}</dd>
        </div>
        <div>
          <dt>Fetch time</dt>
          <dd>{r.fetchDurationMs} ms</dd>
        </div>
      </dl>
      <pre className="raw">
        <code>{r.html}</code>
      </pre>
    </div>
  );
}
