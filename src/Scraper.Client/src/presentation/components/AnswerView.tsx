import { useState } from 'react';
import { splitAnswer } from '../../domain/answer';
import { evidencePath } from '../../domain/graphElements';
import type { AskResponse } from '../../domain/models';
import { Badge } from './common';
import { GraphView } from './GraphView';

/**
 * One answer with its citations. The full page also draws the subgraph and the evidence path;
 * the compact form (chat popup) leaves them out and only says how many edges were used.
 */
export function AnswerView({ result, idPrefix, compact }: { result: AskResponse; idPrefix: string; compact?: boolean }) {
  const edges = result.subgraph?.edges.length ?? 0;
  const [copied, setCopied] = useState(false);
  function copy() {
    void navigator.clipboard?.writeText(result.answer).then(() => {
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    });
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
      <p className={result.answered ? 'answer' : 'answer refusal'}>
        {result.answered
          ? splitAnswer(result.answer, result.citations).map((p, i) =>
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
      {result.citations.length > 0 && (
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
      {result.answered && (
        <div className="answer-tools">
          <button type="button" className="small" onClick={copy}>
            {copied ? 'Copied' : 'Copy answer'}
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
