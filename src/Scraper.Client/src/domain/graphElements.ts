import type { GraphEdge, Subgraph } from './models';

/** One element of a Cytoscape graph: a node (no `source`) or an edge. */
export interface CyElement {
  data: { id: string; label: string; type?: string; depth?: number; source?: string; target?: string };
}

/** Subgraph to Cytoscape elements. Edges whose endpoint is not in the node list are dropped (a hop limit can cut them). */
export function toElements(graph: Subgraph): CyElement[] {
  const ids = new Set(graph.nodes.map((n) => n.id));
  return [
    ...graph.nodes.map((n) => ({ data: { id: n.id, label: n.name, type: n.type, depth: n.depth } })),
    ...graph.edges
      .filter((e) => ids.has(e.source) && ids.has(e.target))
      .map((e) => ({ data: { id: e.id, label: e.type, source: e.source, target: e.target } })),
  ];
}

export interface PathStep {
  edge: GraphEdge;
  from: string;
  to: string;
}

/**
 * The evidence path of a graph answer: the edges of the retrieved subgraph, nearest the question's entities first, each with
 * the names of its two ends. Every step carries its edge's evidence (page URL and the exact text).
 */
export function evidencePath(graph: Subgraph): PathStep[] {
  const name = new Map(graph.nodes.map((n) => [n.id, n.name]));
  return graph.edges
    .filter((e) => name.has(e.source) && name.has(e.target))
    .map((edge) => ({ edge, from: name.get(edge.source) ?? '', to: name.get(edge.target) ?? '' }))
    .sort((a, b) => a.edge.depth - b.edge.depth || a.edge.type.localeCompare(b.edge.type));
}
