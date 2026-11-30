import { useState, type FormEvent } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { useSearch, useSites } from '../../application/hooks';
import { Badge, Empty, ErrorBox, Loading, Pager } from '../components/common';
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
      <h1>Search</h1>
      <form className="inline-form" onSubmit={submit}>
        <label className="grow">
          Keywords
          <input type="search" value={draft} onChange={(e) => setDraft(e.target.value)} placeholder="e.g. machine learning" />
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
        <button type="submit" className="primary">
          Search
        </button>
      </form>

      {!q && <Empty>Enter keywords to search the cleaned documents.</Empty>}
      {q && results.isLoading && <Loading label="Searching…" />}
      {results.error ? <ErrorBox error={results.error} /> : null}
      {results.data && results.data.items.length === 0 && <Empty>No documents match “{q}”.</Empty>}
      {results.data && results.data.items.length > 0 && (
        <>
          <p className="muted">{results.data.totalCount} result(s)</p>
          <ul className="results">
            {results.data.items.map((hit) => (
              <li key={hit.documentId}>
                <Link to={`/documents/${hit.documentId}`} className="result-title">
                  {hit.title || hit.url}
                </Link>
                <div className="meta">
                  <Badge tone="neutral">{hit.site}</Badge> <span className="url">{hit.url}</span> · v{hit.version}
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
