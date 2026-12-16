import { useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { useSearch, useSites } from '../../../application/hooks';
import { SEARCH_SUGGESTIONS, useSuggestions } from './suggestions';
import { Suggestions } from './SuggestionList';
import { Badge, Empty, ErrorBox, Icon, Loading, Pager } from '../common';
import { Snippet } from '../Snippet';

/** Keyword search over every cleaned document. Results open in the page beside the panel. */
export function SearchTab() {
  const [draft, setDraft] = useState('');
  const [q, setQ] = useState('');
  const [site, setSite] = useState('');
  const [page, setPage] = useState(1);
  const sites = useSites();
  const results = useSearch(q, site || undefined, page);
  const [suggestions, shuffle] = useSuggestions(SEARCH_SUGGESTIONS, 4);

  function submit(e: FormEvent) {
    e.preventDefault();
    setQ(draft.trim());
    setPage(1);
  }

  return (
    <div className="tab-scroll">
      <form className="tab-form" onSubmit={submit}>
        <div className="search-input">
          <Icon name="search" />
          <input type="search" aria-label="Keywords" value={draft} onChange={(e) => setDraft(e.target.value)} placeholder="Search jobs, skills, companies…" />
        </div>
        <div className="chat-controls">
          <select
            aria-label="Site"
            value={site}
            onChange={(e) => {
              setSite(e.target.value);
              setPage(1);
            }}
          >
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
      {!q && (
        <>
          <Empty icon="search">Keyword search across all cleaned documents. For a question in plain words, use Ask.</Empty>
          <Suggestions
            items={suggestions}
            intro="Search for"
            onShuffle={shuffle}
            onPick={(s) => {
              setDraft(s);
              setQ(s);
              setPage(1);
            }}
          />
        </>
      )}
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
                </div>
                <Snippet value={hit.snippet} />
              </li>
            ))}
          </ul>
          <Pager data={results.data} onPage={setPage} />
        </>
      )}
    </div>
  );
}
