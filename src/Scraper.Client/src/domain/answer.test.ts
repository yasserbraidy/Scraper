import { describe, expect, it } from 'vitest';
import { splitAnswer } from './answer';
import { radialLayout } from './graphLayout';
import type { Citation, GraphNode } from './models';

const cite = (n: number): Citation => ({ number: n, url: `https://a.test/${n}`, site: 'a', snippet: 's', headingPath: 'h', sourceId: `S${n}` });

describe('splitAnswer', () => {
  it('turns [n] markers into citation parts that carry their citation', () => {
    const parts = splitAnswer('Pays 95k [1]. Needs Rust [2][3].', [cite(1), cite(2)]);
    expect(parts.filter((p) => p.kind === 'cite').map((p) => (p.kind === 'cite' ? p.number : 0))).toEqual([1, 2, 3]);
    const third = parts.filter((p) => p.kind === 'cite')[2];
    expect(third.kind === 'cite' && third.citation).toBeUndefined();
    expect(parts[0]).toEqual({ kind: 'text', text: 'Pays 95k ' });
  });

  it('returns plain text when there are no markers', () => {
    expect(splitAnswer('Nothing cited', [])).toEqual([{ kind: 'text', text: 'Nothing cited' }]);
  });
});

describe('radialLayout', () => {
  const node = (id: string, depth: number): GraphNode => ({ id, type: 'Skill', name: id, depth });

  it('puts a single focus node in the centre and further hops on larger rings', () => {
    const placed = radialLayout([node('a', 0), node('b', 1), node('c', 1), node('d', 2)], 400, 400);
    const at = (id: string) => placed.find((p) => p.id === id)!;
    expect([at('a').x, at('a').y]).toEqual([200, 200]);
    const dist = (id: string) => Math.hypot(at(id).x - 200, at(id).y - 200);
    expect(dist('d')).toBeGreaterThan(dist('b'));
    expect(dist('b')).toBeCloseTo(dist('c'));
  });

  it('is deterministic', () => {
    const nodes = [node('a', 0), node('b', 1)];
    expect(radialLayout(nodes, 300, 300)).toEqual(radialLayout(nodes, 300, 300));
  });
});
