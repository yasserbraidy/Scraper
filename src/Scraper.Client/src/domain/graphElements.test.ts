import { describe, expect, it } from 'vitest';
import { evidencePath, toElements } from './graphElements';
import type { GraphEdge, Subgraph } from './models';

const edge = (id: string, source: string, target: string, type: string, depth: number): GraphEdge => ({
  id,
  source,
  target,
  type,
  properties: '{}',
  depth,
  evidence: [{ chunkId: `c-${id}`, url: `https://x.test/${id}`, span: 'quote' }],
});

const graph: Subgraph = {
  nodes: [
    { id: 'a', type: 'Skill', name: 'Rust', depth: 0 },
    { id: 'b', type: 'Job', name: 'Rust dev', depth: 1 },
    { id: 'c', type: 'Company', name: 'Acme', depth: 2 },
  ],
  edges: [edge('e2', 'b', 'c', 'POSTED_BY', 2), edge('e1', 'b', 'a', 'REQUIRES_SKILL', 1), edge('e3', 'b', 'zzz', 'LOCATED_IN', 1)],
  seeds: ['a'],
};

describe('toElements', () => {
  it('turns nodes and edges into Cytoscape elements and drops edges with a missing end', () => {
    const els = toElements(graph);
    expect(els.filter((e) => !e.data.source).map((e) => e.data.label)).toEqual(['Rust', 'Rust dev', 'Acme']);
    expect(els.filter((e) => e.data.source).map((e) => e.data.id)).toEqual(['e2', 'e1']);
  });
});

describe('evidencePath', () => {
  it('lists the edges nearest the question first, with the names of both ends and their evidence', () => {
    const path = evidencePath(graph);
    expect(path.map((s) => `${s.from} -${s.edge.type}-> ${s.to}`)).toEqual(['Rust dev -REQUIRES_SKILL-> Rust', 'Rust dev -POSTED_BY-> Acme']);
    expect(path[0].edge.evidence[0].url).toBe('https://x.test/e1');
  });
});
