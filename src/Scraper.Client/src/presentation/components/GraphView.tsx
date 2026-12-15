import { useMemo, useState } from 'react';
import type { GraphEdge, Subgraph } from '../../domain/models';
import { radialLayout } from '../../domain/graphLayout';

const COLORS: Record<string, string> = {
  Job: '#3b82f6',
  Company: '#f59e0b',
  Skill: '#10b981',
  Location: '#8b5cf6',
  Category: '#ec4899',
  Seniority: '#06b6d4',
};

const W = 760;
const H = 460;

/** The retrieved subgraph as an SVG: nodes coloured by type, edges labelled by type; click an edge to see where it comes from. */
export function GraphView({ graph, onSelectNode }: { graph: Subgraph; onSelectNode?: (id: string) => void }) {
  const [selected, setSelected] = useState<GraphEdge | null>(null);
  const nodes = useMemo(() => radialLayout(graph.nodes, W, H), [graph.nodes]);
  const byId = useMemo(() => new Map(nodes.map((n) => [n.id, n])), [nodes]);

  return (
    <div className="graph-view">
      <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Knowledge subgraph">
        {graph.edges.map((e) => {
          const a = byId.get(e.source);
          const b = byId.get(e.target);
          if (!a || !b) return null;
          const active = selected?.id === e.id;
          return (
            <g key={e.id} className={`graph-edge${active ? ' active' : ''}`} onClick={() => setSelected(e)}>
              <line x1={a.x} y1={a.y} x2={b.x} y2={b.y} />
              <line x1={a.x} y1={a.y} x2={b.x} y2={b.y} className="hit" />
              <text x={(a.x + b.x) / 2} y={(a.y + b.y) / 2} textAnchor="middle">
                {e.type}
              </text>
            </g>
          );
        })}
        {nodes.map((n) => (
          <g key={n.id} className="graph-node" onClick={() => onSelectNode?.(n.id)}>
            <circle cx={n.x} cy={n.y} r={n.depth === 0 ? 11 : 8} fill={COLORS[n.type] ?? '#6b7280'} />
            <text x={n.x} y={n.y - 14} textAnchor="middle">
              {n.name.length > 28 ? `${n.name.slice(0, 27)}…` : n.name}
            </text>
          </g>
        ))}
      </svg>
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
            {byId.get(selected.source)?.name} — {selected.type} → {byId.get(selected.target)?.name}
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
