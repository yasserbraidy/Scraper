import { useState, type FormEvent } from 'react';
import { useAsk, useSites } from '../../application/hooks';
import type { AskMode } from '../../domain/models';
import { AnswerView } from '../components/AnswerView';
import { ErrorBox, Icon, Loading, PageHeader } from '../components/common';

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
          <button type="submit" className="primary" disabled={ask.isPending || !question.trim()}>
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
          <AnswerView result={result} idPrefix="ask" />
        </section>
      )}
    </>
  );
}
