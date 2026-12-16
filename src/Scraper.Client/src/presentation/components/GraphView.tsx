import cytoscape, { type Core } from 'cytoscape';
import { useEffect, useMemo, useRef, useState } from 'react';
import { toElements } from '../../domain/graphElements';
import type { GraphEdge, Subgraph } from '../../domain/models';

const COLORS: Record<string, string> = {
  Job: '#0f766e',
  Company: '#d97706',
  Skill: '#2563eb',
  Location: '#64748b',
  Category: '#65a30d',
  Seniority: '#e11d48',
};

/**
 * A subgraph drawn with Cytoscape.js: nodes coloured by type, the question's entities (depth 0) in the centre and each further
 * hop on a larger ring. Click an edge to see the pages and the exact text it comes from; click a node to explore from it.
 */
export function GraphView({ graph, onSelectNode }: { graph: Subgraph; onSelectNode?: (id: string) => void }) {
  const box = useRef<HTMLDivElement>(null);
  const cy = useRef<Core | null>(null);
  const [selected, setSelected] = useState<GraphEdge | null>(null);
  const names = useMemo(() => new Map(graph.nodes.map((n) => [n.id, n.name])), [graph.nodes]);
  const edges = useMemo(() => new Map(graph.edges.map((e) => [e.id, e])), [graph.edges]);
  const pick = useRef(onSelectNode);
  pick.current = onSelectNode;

  useEffect(() => {
    if (!box.current) return;
    const instance = cytoscape({
      container: box.current,
      elements: toElements(graph),
      layout: { name: 'concentric', concentric: (n) => 10 - (n.data('depth') as number), levelWidth: () => 1, minNodeSpacing: 60, padding: 32, animate: false },
      style: [
        { selector: 'node', style: { label: 'data(label)', 'font-size': 10, 'text-valign': 'top', 'text-margin-y': -4, 'background-color': (n) => COLORS[n.data('type') as string] ?? '#6b7280', width: 16, height: 16, 'text-wrap': 'ellipsis', 'text-max-width': '120px' } },
        { selector: 'node[depth = 0]', style: { width: 24, height: 24 } },
        { selector: 'edge', style: { label: 'data(label)', 'font-size': 7, 'curve-style': 'bezier', 'target-arrow-shape': 'triangle', width: 1.4, 'line-color': '#94a3b8', 'target-arrow-color': '#94a3b8', 'text-rotation': 'autorotate' } },
        { selector: 'edge:selected', style: { width: 3, 'line-color': '#0f766e', 'target-arrow-color': '#0f766e' } },
      ],
      minZoom: 0.3,
      maxZoom: 3,
    });
    instance.on('tap', 'edge', (ev) => setSelected(edges.get(ev.target.id() as string) ?? null));
    instance.on('tap', 'node', (ev) => pick.current?.(ev.target.id() as string));
    cy.current = instance;
    setSelected(null);
    return () => {
      instance.destroy();
      cy.current = null;
    };
  }, [graph, edges]);

  return (
    <div className="graph-view">
      <div ref={box} className="graph-canvas" role="img" aria-label="Knowledge subgraph" />
      <div className="graph-legend">
        {Object.entries(COLORS).map(([type, color]) => (
          <span key={type}>
            <i style={{ background: color }} />
            {type}
          </span>
        ))}
      </div>
      {selected ? (
        <div className="graph-evidence" aria-live="polite">
          <strong>
            {names.get(selected.source)} — {selected.type} → {names.get(selected.target)}
          </strong>
          {selected.evidence.map((ev) => (
            <p key={ev.chunkId}>
              <a href={ev.url} target="_blank" rel="noreferrer">
                {ev.url}
              </a>
              <q>{ev.span}</q>
            </p>
          ))}
        </div>
      ) : (
        <p className="muted">Click an edge to see the page and the exact text it comes from.</p>
      )}
    </div>
  );
}
