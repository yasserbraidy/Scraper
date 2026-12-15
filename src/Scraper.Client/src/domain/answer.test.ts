import { describe, expect, it } from 'vitest';
import { splitAnswer } from './answer';
import type { Citation } from './models';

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
