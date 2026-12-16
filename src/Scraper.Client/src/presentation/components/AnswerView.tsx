import { useEffect, useState } from 'react';
import { splitAnswer, type AnswerPart } from '../../domain/answer';
import { evidencePath } from '../../domain/graphElements';
import type { AskResponse } from '../../domain/models';
import { Badge } from './common';
import { GraphView } from './GraphView';

/** Copies text to the clipboard; falls back to a hidden textarea where the clipboard API is missing or refused (insecure origin, no permission). */
export async function copyText(text: string): Promise<boolean> {
  try {
    if (navigator.clipboard?.writeText) {
      await navigator.clipboard.writeText(text);
      return true;
    }
  } catch {
    // Fall through to the legacy path.
  }
  const area = document.createElement('textarea');
  area.value = text;
  area.setAttribute('readonly', '');
  area.style.cssText = 'position:fixed;top:0;left:0;opacity:0';
  document.body.appendChild(area);
  area.select();
  try {
    return document.execCommand('copy');
  } catch {
    return false;
  } finally {
    area.remove();
  }
}

/** Splits the answer parts into the units that are revealed one by one while it is "typed": words (with their spaces) and citation markers. */
export function revealUnits(parts: AnswerPart[]): AnswerPart[] {
  return parts.flatMap((p) => (p.kind === 'text' ? (p.text.match(/\s*\S+\s*|\s+/g) ?? []).map((w): AnswerPart => ({ kind: 'text', text: w })) : [p]));
}

/** How many units are visible: all of them at once when not typing (or when the user prefers reduced motion), else growing until about 2.5 s have passed. */
export function useTyping(total: number, typing: boolean, onDone?: () => void): number {
  const reduced = typeof window !== 'undefined' && window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
  const [shown, setShown] = useState(typing && !reduced ? 0 : total);
  useEffect(() => {
    if (!typing || reduced || shown >= total) return;
    const step = Math.max(1, Math.ceil(total / 70));
    const timer = setTimeout(() => setShown((s) => Math.min(total, s + step)), 35);
    return () => clearTimeout(timer);
  }, [typing, reduced, shown, total]);
  const done = !typing || reduced || shown >= total;
  useEffect(() => {
    if (typing && done) onDone?.();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [done]);
  return done ? total : shown;
}

/**
 * One answer with its citations. The full page also draws the subgraph and the evidence path;
 * the compact form (chat popup) leaves them out and only says how many edges were used.
 */
export function AnswerView({ result, idPrefix, compact, typing, onTyped }: { result: AskResponse; idPrefix: string; compact?: boolean; typing?: boolean; onTyped?: () => void }) {
  const edges = result.subgraph?.edges.length ?? 0;
  const [copied, setCopied] = useState<'ok' | 'failed' | null>(null);
  const units = revealUnits(splitAnswer(result.answered ? result.answer : '', result.citations));
  const shown = useTyping(units.length, Boolean(typing) && result.answered, onTyped);
  const writing = Boolean(typing) && result.answered && shown < units.length;
  async function copy() {
    const done = await copyText(result.answer);
    setCopied(done ? 'ok' : 'failed');
    setTimeout(() => setCopied(null), 2000);
  }
  return (
    <div className="answer-view">
      <div className="ask-head">
        <Badge tone={result.answered ? 'ok' : 'warn'}>{result.answered ? 'Answered' : 'No answer in the sources'}</Badge>
        <Badge tone="neutral" plain>
          {result.mode === 'graph' ? 'GraphRAG' : 'RAG'} · {result.stats.retrieval}
        </Badge>
        {result.stats.cacheHit && (
          <Badge tone="ok" plain>
            cached · free
          </Badge>
        )}
        {result.stats.removedCitations + result.stats.removedClaims > 0 && (
          <Badge tone="info" plain>
            {result.stats.removedCitations} citation(s) and {result.stats.removedClaims} unsupported sentence(s) removed
          </Badge>
        )}
      </div>
      <p className={(result.answered ? 'answer' : 'answer refusal') + (writing ? ' typing' : '')}>
        {result.answered
          ? units.slice(0, shown).map((p, i) =>
              p.kind === 'text' ? (
                <span key={i}>{p.text}</span>
              ) : p.citation ? (
                <a key={i} className="cite" href={`#${idPrefix}-cite-${p.number}`} title={p.citation.snippet}>
                  [{p.number}]
                </a>
              ) : (
                <span key={i}>[{p.number}]</span>
              ),
            )
          : result.answer}
      </p>
      {!writing && result.citations.length > 0 && (
        <ol className="citations">
          {result.citations.map((c) => (
            <li key={c.number} id={`${idPrefix}-cite-${c.number}`}>
              <a href={c.url} target="_blank" rel="noreferrer">
                {c.url}
              </a>
              <q>{c.snippet}</q>
            </li>
          ))}
        </ol>
      )}
      {!writing && result.answered && (
        <div className="answer-tools">
          <button type="button" className="small" onClick={() => void copy()}>
            {copied === 'ok' ? 'Copied' : copied === 'failed' ? 'Could not copy: select the text instead' : 'Copy answer'}
          </button>
        </div>
      )}
      {compact && edges > 0 && <small className="muted">Used {edges} graph edges. Switch to the Graph tab to explore it.</small>}
      {!compact && result.subgraph && edges > 0 && (
        <>
          <h3>Subgraph used</h3>
          <GraphView graph={result.subgraph} />
          <h3>Evidence path</h3>
          <ol className="evidence-path">
            {evidencePath(result.subgraph).map(({ edge, from, to }) => (
              <li key={edge.id}>
                <strong>
                  {from} — {edge.type} → {to}
                </strong>
                {edge.evidence.map((ev) => (
                  <span key={ev.chunkId}>
                    <a href={ev.url} target="_blank" rel="noreferrer">
                      {ev.url}
                    </a>
                    <q>{ev.span}</q>
                  </span>
                ))}
              </li>
            ))}
          </ol>
        </>
      )}
      <details>
        <summary>Retrieved sources ({result.sources.length})</summary>
        <ol className="citations">
          {result.sources.map((s) => (
            <li key={s.id}>
              <a href={s.url} target="_blank" rel="noreferrer">
                {s.url}
              </a>
              <small>{s.headingPath}</small>
            </li>
          ))}
        </ol>
      </details>
    </div>
  );
}
