import type { Citation } from './models';

export type AnswerPart = { kind: 'text'; text: string } | { kind: 'cite'; number: number; citation: Citation | undefined };

/**
 * Splits an answer such as "It pays 95k [1]. Needs Rust [2][3]." into text and citation parts so the page can render each
 * marker as a link to its source. A marker without a matching citation stays visible but has no link.
 */
export function splitAnswer(answer: string, citations: Citation[]): AnswerPart[] {
  const parts: AnswerPart[] = [];
  const re = /\[(\d+)\]/g;
  let last = 0;
  for (let m = re.exec(answer); m; m = re.exec(answer)) {
    if (m.index > last) parts.push({ kind: 'text', text: answer.slice(last, m.index) });
    const number = Number.parseInt(m[1], 10);
    parts.push({ kind: 'cite', number, citation: citations.find((c) => c.number === number) });
    last = m.index + m[0].length;
  }
  if (last < answer.length) parts.push({ kind: 'text', text: answer.slice(last) });
  return parts;
}
