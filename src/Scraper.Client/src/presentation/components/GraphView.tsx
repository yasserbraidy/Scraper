import cytoscape, { type Core } from 'cytoscape';
import { useEffect, useMemo, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { toElements } from '../../domain/graphElements';
import type { GraphEdge, Subgraph } from '../../domain/models';
import { Icon } from './common';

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
  const [maximized, setMaximized] = useState(false);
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
  }, [graph, edges, maximized]);

  // The canvas changes size when maximized (or restored): redraw it to fit, and let Esc restore it.
  useEffect(() => {
    const frame = requestAnimationFrame(() => {
      const g = cy.current;
      if (!g) return;
      g.resize();
      g.fit(undefined, 32);
      // A small graph should not be blown up to fill the screen.
      if (g.zoom() > 1.3) {
        g.zoom({ level: 1.3, renderedPosition: { x: g.width() / 2, y: g.height() / 2 } });
        g.center();
      }
    });
    if (!maximized) return () => cancelAnimationFrame(frame);
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && setMaximized(false);
    window.addEventListener('keydown', onKey);
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener('keydown', onKey);
    };
  }, [maximized]);

  const view = (
    <div className={`graph-view${maximized ? ' maximized' : ''}`} role={maximized ? 'dialog' : undefined} aria-modal={maximized || undefined} aria-label={maximized ? 'Knowledge graph' : undefined}>
      <div className="graph-stage">
        <div ref={box} className="graph-canvas" role="img" aria-label="Knowledge subgraph" />
        <button type="button" className="graph-max small" onClick={() => setMaximized((m) => !m)} aria-pressed={maximized} title={maximized ? 'Back to the panel (Esc)' : 'Maximize the graph'}>
          <Icon name={maximized ? 'shrink' : 'expand'} />
          {maximized ? 'Close' : 'Maximize'}
        </button>
      </div>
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
  // Maximized, it is drawn on the page itself so the side panel cannot clip or cover it.
  return maximized ? createPortal(view, document.body) : view;
}
