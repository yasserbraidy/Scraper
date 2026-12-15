import { useState, type FormEvent } from 'react';
import { useGraphSearch, useNeighbors } from '../../application/hooks';
import { Empty, ErrorBox, Icon, Loading, PageHeader } from '../components/common';
import { GraphView } from '../components/GraphView';

export function GraphPage() {
  const [draft, setDraft] = useState('');
  const [q, setQ] = useState('');
  const [node, setNode] = useState<string | null>(null);
  const [depth, setDepth] = useState(2);
  const hits = useGraphSearch(q);
  const graph = useNeighbors(node, depth);

  function submit(e: FormEvent) {
    e.preventDefault();
    setQ(draft.trim());
    setNode(null);
  }

  return (
    <>
      <PageHeader title="Graph" subtitle="Explore the knowledge graph: companies, jobs, skills, places and categories, each edge backed by evidence." />
      <form className="search-hero" onSubmit={submit}>
        <div className="search-box">
          <div className="search-input">
            <Icon name="search" />
            <input type="search" aria-label="Node name" placeholder="A company, skill or place, e.g. Kubernetes" value={draft} onChange={(e) => setDraft(e.target.value)} />
          </div>
          <button type="submit" className="btn btn-primary">
            Find
          </button>
        </div>
        <label className="ask-options">
          Hops
          <select aria-label="Depth" value={depth} onChange={(e) => setDepth(Number.parseInt(e.target.value, 10))}>
            {[1, 2, 3].map((d) => (
              <option key={d} value={d}>
                {d}
              </option>
            ))}
          </select>
        </label>
      </form>
      {hits.isError && <ErrorBox error={hits.error} />}
      {hits.data && hits.data.length === 0 && <Empty>No node matches “{q}”.</Empty>}
      {hits.data && hits.data.length > 0 && (
        <ul className="node-hits">
          {hits.data.map((h) => (
            <li key={h.id}>
              <button type="button" className={node === h.id ? 'on' : ''} onClick={() => setNode(h.id)}>
                {h.name} <small>{h.type} · {h.degree} edges</small>
              </button>
            </li>
          ))}
        </ul>
      )}
      {graph.isLoading && <Loading />}
      {graph.isError && <ErrorBox error={graph.error} />}
      {graph.data && <GraphView graph={graph.data} onSelectNode={setNode} />}
    </>
  );
}
