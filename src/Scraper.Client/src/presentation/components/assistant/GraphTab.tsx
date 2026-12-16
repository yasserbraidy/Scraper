import { useState, type FormEvent } from 'react';
import { useGraphSearch, useNeighbors } from '../../../application/hooks';
import { GRAPH_SUGGESTIONS, useSuggestions } from './suggestions';
import { Suggestions } from './SuggestionList';
import { Empty, ErrorBox, Icon, Loading } from '../common';
import { GraphView } from '../GraphView';

/** Explore the knowledge graph around a company, skill or place; every edge is backed by evidence. */
export function GraphTab({ visible }: { visible: boolean }) {
  const [draft, setDraft] = useState('');
  const [q, setQ] = useState('');
  const [node, setNode] = useState<string | null>(null);
  const [depth, setDepth] = useState(1);
  const hits = useGraphSearch(q);
  // With no explicit pick, the best match is drawn at once.
  const active = node ?? hits.data?.[0]?.id ?? null;
  const graph = useNeighbors(active, depth);
  const [suggestions, shuffle] = useSuggestions(GRAPH_SUGGESTIONS, 4);

  function submit(e: FormEvent) {
    e.preventDefault();
    setQ(draft.trim());
    setNode(null);
  }

  return (
    <div className="tab-scroll">
      <form className="tab-form" onSubmit={submit}>
        <div className="search-input">
          <Icon name="search" />
          <input type="search" aria-label="Node name" placeholder="A company, skill or place, e.g. Kubernetes" value={draft} onChange={(e) => setDraft(e.target.value)} />
        </div>
        <div className="chat-controls">
          <label className="inline">
            Hops
            <select aria-label="Depth" value={depth} onChange={(e) => setDepth(Number.parseInt(e.target.value, 10))}>
              {[1, 2, 3].map((d) => (
                <option key={d} value={d}>
                  {d}
                </option>
              ))}
            </select>
          </label>
          <button type="submit" className="primary">
            Find
          </button>
        </div>
      </form>
      {!q && (
        <>
          <Empty icon="link">Search for a company, skill or place to draw its neighbourhood. Click a node to re-centre, an edge to see its evidence.</Empty>
          <Suggestions
            items={suggestions}
            intro="Explore"
            onShuffle={shuffle}
            onPick={(s) => {
              setDraft(s);
              setQ(s);
              setNode(null);
            }}
          />
        </>
      )}
      {hits.isError && <ErrorBox error={hits.error} />}
      {hits.data && hits.data.length === 0 && <Empty>No node matches “{q}”.</Empty>}
      {hits.data && hits.data.length > 1 && (
        <ul className="node-hits">
          {hits.data.map((h) => (
            <li key={h.id}>
              <button type="button" className={active === h.id ? 'on' : ''} onClick={() => setNode(h.id)}>
                {h.name}
                <small>
                  {h.type} · {h.degree}
                </small>
              </button>
            </li>
          ))}
        </ul>
      )}
      {graph.isLoading && <Loading />}
      {graph.isError && <ErrorBox error={graph.error} />}
      {visible && graph.data && <GraphView graph={graph.data} onSelectNode={setNode} />}
    </div>
  );
}
