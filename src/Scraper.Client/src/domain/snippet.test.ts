import { describe, expect, it } from 'vitest';
import { parseSnippet } from './snippet';

describe('parseSnippet', () => {
  it('splits matches into highlighted parts', () => {
    expect(parseSnippet('a <mark>big</mark> cat')).toEqual([
      { text: 'a ', highlight: false },
      { text: 'big', highlight: true },
      { text: ' cat', highlight: false },
    ]);
  });

  it('decodes HTML entities to plain text and never produces markup', () => {
    const parts = parseSnippet('&lt;script&gt;alert(1)&lt;/script&gt; <mark>x</mark> &amp; y');
    expect(parts[0]).toEqual({ text: '<script>alert(1)</script> ', highlight: false });
    expect(parts[1]).toEqual({ text: 'x', highlight: true });
    expect(parts[2]).toEqual({ text: ' & y', highlight: false });
  });

  it('returns nothing for an empty snippet', () => {
    expect(parseSnippet('')).toEqual([]);
  });
});
