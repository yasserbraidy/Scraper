import type { GraphNode } from './models';

export interface PlacedNode extends GraphNode {
  x: number;
  y: number;
}

/**
 * Radial layout: the focus nodes (depth 0) in the centre, each further hop on a larger ring, nodes spread evenly around
 * their ring. Deterministic, so the same subgraph always looks the same.
 */
export function radialLayout(nodes: GraphNode[], width: number, height: number): PlacedNode[] {
  const cx = width / 2;
  const cy = height / 2;
  const maxDepth = Math.max(0, ...nodes.map((n) => n.depth));
  const ring = maxDepth === 0 ? 0 : (Math.min(width, height) / 2 - 40) / maxDepth;
  const byDepth = new Map<number, GraphNode[]>();
  for (const n of nodes) byDepth.set(n.depth, [...(byDepth.get(n.depth) ?? []), n]);

  const placed: PlacedNode[] = [];
  for (const [depth, group] of byDepth) {
    group.forEach((n, i) => {
      if (depth === 0 && group.length === 1) {
        placed.push({ ...n, x: cx, y: cy });
        return;
      }
      const radius = depth === 0 ? Math.min(width, height) / 12 : ring * depth;
      const angle = (2 * Math.PI * i) / group.length - Math.PI / 2;
      placed.push({ ...n, x: cx + radius * Math.cos(angle), y: cy + radius * Math.sin(angle) });
    });
  }
  return placed;
}
