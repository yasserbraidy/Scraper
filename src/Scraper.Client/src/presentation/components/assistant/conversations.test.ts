import { describe, expect, it } from 'vitest';
import { MAX_CONVERSATIONS, normalize, titleOf, trim, type Conversation } from './conversations';

const conv = (id: string, updatedAt: number, turns: Conversation['turns'] = []): Conversation => ({ id, title: id, updatedAt, turns });

describe('conversations', () => {
  /** A long first question is cut to a readable title and whitespace is collapsed. */
  it('titles a conversation after its first question', () => {
    expect(titleOf('  Which   jobs need Kubernetes? ')).toBe('Which jobs need Kubernetes?');
    expect(titleOf('x'.repeat(100))).toHaveLength(58);
  });

  /** The list is newest first and capped, so old conversations do not grow storage without limit. */
  it('sorts newest first and keeps at most the cap', () => {
    const many = Array.from({ length: MAX_CONVERSATIONS + 5 }, (_, i) => conv(`c${i}`, i));
    const out = normalize(many);
    expect(out).toHaveLength(MAX_CONVERSATIONS);
    expect(out[0].id).toBe(`c${MAX_CONVERSATIONS + 4}`);
  });

  /** A question whose answer never arrived (page closed) is shown as an error, not as an endless spinner. */
  it('turns an unanswered question into an error after a reload', () => {
    const out = normalize([conv('a', 1, [{ id: 1, question: 'q', mode: 'rag' }])]);
    expect(out[0].turns[0].error).toContain('No answer');
  });

  /** A question that is still being answered in this session must not be marked as failed: only conversations loaded from storage are normalized. */
  it('trim keeps an in-flight question pending', () => {
    const out = trim([conv('a', 1, [{ id: 1, question: 'q', mode: 'rag' }])]);
    expect(out[0].turns[0].error).toBeUndefined();
  });

  /** A saved turn that has both an answer and the stale error keeps only the answer. */
  it('drops a stale error when the turn has an answer', () => {
    const result = { answered: true } as never;
    const out = normalize([conv('a', 1, [{ id: 1, question: 'q', mode: 'rag', result, error: 'No answer: the page was closed before it arrived.' }])]);
    expect(out[0].turns[0].error).toBeUndefined();
  });
});
