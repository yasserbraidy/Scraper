import { useState, type FormEvent } from 'react';
import { useAsk, useSites } from '../../application/hooks';
import { splitAnswer } from '../../domain/answer';
import type { AskMode } from '../../domain/models';
import { Badge, ErrorBox, Icon, Loading, PageHeader } from '../components/common';
import { GraphView } from '../components/GraphView';
import { evidencePath } from '../../domain/graphElements';

export function AskPage() {
  const [question, setQuestion] = useState('');
  const [mode, setMode] = useState<AskMode>('rag');
  const [site, setSite] = useState('');
  const sites = useSites();
  const ask = useAsk();
  const result = ask.data;

  function submit(e: FormEvent) {
    e.preventDefault();
    if (question.trim()) ask.mutate({ question: question.trim(), mode, site: mode === 'rag' && site ? site : undefined });
  }

  return (
    <>
      <PageHeader title="Ask" subtitle="Answers come only from the crawled pages and every claim cites its source." />
      <form className="search-hero" onSubmit={submit}>
        <div className="search-box">
          <div className="search-input">
            <Icon name="search" />
            <input
              type="text"
              aria-label="Question"
              placeholder="e.g. Which Arbeitnow jobs need Kubernetes?"
              value={question}
              onChange={(e) => setQuestion(e.target.value)}
            />
          </div>
          <button type="submit" className="btn btn-primary" disabled={ask.isPending || !question.trim()}>
            Ask
          </button>
        </div>
        <div className="ask-options">
          <div role="group" aria-label="Answer mode" className="segmented">
            <button type="button" className={mode === 'rag' ? 'on' : ''} aria-pressed={mode === 'rag'} onClick={() => setMode('rag')}>
              RAG
            </button>
            <button type="button" className={mode === 'graph' ? 'on' : ''} aria-pressed={mode === 'graph'} onClick={() => setMode('graph')}>
              GraphRAG
            </button>
          </div>
          {mode === 'rag' && (
            <select aria-label="Site" value={site} onChange={(e) => setSite(e.target.value)}>
              <option value="">All sites</option>
              {(sites.data ?? []).map((s) => (
                <option key={s.key} value={s.key}>
                  {s.name}
                </option>
              ))}
            </select>
          )}
        </div>
      </form>

      {ask.isPending && <Loading label="Retrieving and answering…" />}
      {ask.isError && <ErrorBox error={ask.error} />}

      {result && (
        <section className="card ask-result" aria-live="polite">
          <div className="ask-head">
            <Badge tone={result.answered ? 'ok' : 'warn'}>{result.answered ? 'Answered' : 'No answer in the sources'}</Badge>
            <Badge tone="neutral" plain>
              {result.mode === 'graph' ? 'GraphRAG' : 'RAG'} · {result.stats.retrieval}
            </Badge>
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
                    <a key={i} className="cite" href={`#cite-${p.number}`} title={p.citation.snippet}>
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
                <li key={c.number} id={`cite-${c.number}`}>
                  <a href={c.url} target="_blank" rel="noreferrer">
                    {c.url}
                  </a>
                  <q>{c.snippet}</q>
                </li>
              ))}
            </ol>
          )}
          {result.subgraph && result.subgraph.edges.length > 0 && (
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
        </section>
      )}
    </>
  );
}
