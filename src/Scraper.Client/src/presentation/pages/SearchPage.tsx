import { useState, type FormEvent } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { useSearch, useSites } from '../../application/hooks';
import { Badge, Empty, ErrorBox, Icon, Loading, PageHeader, Pager } from '../components/common';
import { Snippet } from '../components/Snippet';

export function SearchPage() {
  const [params, setParams] = useSearchParams();
  const q = params.get('q') ?? '';
  const site = params.get('site') ?? '';
  const page = Number.parseInt(params.get('page') ?? '1', 10) || 1;

  const [draft, setDraft] = useState(q);
  const sites = useSites();
  const results = useSearch(q, site || undefined, page);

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
      <PageHeader title="Search" subtitle="Full-text search across every cleaned document, with highlighted snippets." />
      <form className="search-hero" onSubmit={submit}>
        <div className="search-box">
          <div className="search-input">
            <Icon name="search" />
            <input
              type="search"
              aria-label="Keywords"
              value={draft}
              onChange={(e) => setDraft(e.target.value)}
              placeholder="Search jobs, skills, companies…"
            />
          </div>
          <select aria-label="Site" value={site} onChange={(e) => update({ site: e.target.value, page: '' })}>
            <option value="">All sites</option>
            {sites.data?.map((s) => (
              <option key={s.key} value={s.key}>
                {s.name}
              </option>
            ))}
          </select>
          <button type="submit" className="primary">
            Search
          </button>
        </div>
      </form>

      {!q && <Empty icon="search">Enter keywords to search the cleaned documents.</Empty>}
      {q && results.isLoading && <Loading label="Searching…" />}
      {results.error ? <ErrorBox error={results.error} /> : null}
      {results.data && results.data.items.length === 0 && <Empty icon="search">No documents match “{q}”.</Empty>}
      {results.data && results.data.items.length > 0 && (
        <>
          <p className="result-count">{results.data.totalCount} result(s)</p>
          <ul className="results">
            {results.data.items.map((hit) => (
              <li key={hit.documentId}>
                <Link to={`/documents/${hit.documentId}`} className="result-title">
                  {hit.title || hit.url}
                </Link>
                <div className="meta">
                  <Badge tone="info" plain>
                    {hit.site}
                  </Badge>
                  <Badge tone="neutral" plain>
                    v{hit.version}
                  </Badge>
                  <span className="url muted">{hit.url}</span>
                </div>
                <Snippet value={hit.snippet} />
              </li>
            ))}
          </ul>
          <Pager data={results.data} onPage={(p) => update({ page: String(p) })} />
        </>
      )}
    </>
  );
}
