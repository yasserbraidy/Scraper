import { describe, expect, it } from 'vitest';
import { splitAnswer } from '../../domain/answer';
import { revealUnits } from './AnswerView';

describe('revealUnits', () => {
  it('splits an answer into words with their spaces and keeps each citation marker as one unit, so the text can be revealed step by step', () => {
    const units = revealUnits(splitAnswer('It pays 95k [1]. Needs Rust [2][3].', []));
    expect(units.filter((u) => u.kind === 'cite').map((u) => (u.kind === 'cite' ? u.number : 0))).toEqual([1, 2, 3]);
    const text = units.map((u) => (u.kind === 'text' ? u.text : `[${u.number}]`)).join('');
    expect(text).toBe('It pays 95k [1]. Needs Rust [2][3].');
  });

  it('returns no units for an empty answer', () => {
    expect(revealUnits(splitAnswer('', []))).toEqual([]);
  });
});
