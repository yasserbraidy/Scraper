import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useAsk, useSites } from '../../../application/hooks';
import type { AskMode, AskResponse } from '../../../domain/models';
import { ApiError } from '../../../infrastructure/api/httpClient';
import { AnswerView } from '../AnswerView';
import { Icon, Loading } from '../common';

interface Turn {
  id: number;
  question: string;
  mode: AskMode;
  result?: AskResponse;
  error?: string;
}

const SUGGESTIONS = ['Which Arbeitnow jobs need Kubernetes?', 'What does Camunda want in a Senior SRE?', 'Which companies hire in Berlin?'];

const MODE_HINT: Record<AskMode, string> = {
  rag: 'RAG finds the most relevant passages and answers from them.',
  graph: 'GraphRAG follows links between companies, skills and places, so it suits multi-step questions.',
};

/** The chat: questions answered only from the crawled pages, each claim cited. */
export function AskTab({ active }: { active: boolean }) {
  const [turns, setTurns] = useState<Turn[]>([]);
  const [question, setQuestion] = useState('');
  const [mode, setMode] = useState<AskMode>('rag');
  const [site, setSite] = useState('');
  const sites = useSites();
  const ask = useAsk();
  const next = useRef(1);
  const input = useRef<HTMLTextAreaElement>(null);
  const end = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (active) input.current?.focus();
  }, [active]);

  useEffect(() => {
    end.current?.scrollIntoView?.({ block: 'end' });
  }, [turns, ask.isPending]);

  function send(text: string, m: AskMode = mode) {
    const q = text.trim();
    if (!q || ask.isPending) return;
    const id = next.current++;
    setTurns((t) => [...t, { id, question: q, mode: m }]);
    setQuestion('');
    ask.mutate(
      { question: q, mode: m, site: m === 'rag' && site ? site : undefined },
      {
        onSuccess: (result) => setTurns((t) => t.map((x) => (x.id === id ? { ...x, result } : x))),
        onError: (err) =>
          setTurns((t) =>
            t.map((x) => (x.id === id ? { ...x, error: err instanceof ApiError || err instanceof Error ? err.message : 'Something went wrong.' } : x)),
          ),
      },
    );
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    send(question);
  }

  const last = turns[turns.length - 1];
  const otherMode: AskMode = last?.mode === 'rag' ? 'graph' : 'rag';

  return (
    <>
      <div className="chat-body" aria-live="polite">
        {turns.length === 0 && (
          <div className="chat-empty">
            <p>Ask about jobs, companies, skills or places. Answers come only from the crawled pages. Try:</p>
            {SUGGESTIONS.map((s) => (
              <button key={s} type="button" className="chip-btn" onClick={() => send(s)}>
                {s}
              </button>
            ))}
          </div>
        )}
        {turns.map((t) => (
          <div key={t.id} className="chat-turn">
            <p className="chat-q">{t.question}</p>
            {t.result && <AnswerView result={t.result} idPrefix={`chat-${t.id}`} compact />}
            {t.error && (
              <p className="alert alert-error" role="alert">
                <Icon name="alert" />
                {t.error}
              </p>
            )}
            {!t.result && !t.error && <Loading label="Retrieving and answering…" />}
          </div>
        ))}
        {last?.result && !ask.isPending && (
          <div className="chat-actions">
            <button type="button" className="small" onClick={() => send(last.question, otherMode)}>
              Try again with {otherMode === 'graph' ? 'GraphRAG' : 'RAG'}
            </button>
            <button type="button" className="small" onClick={() => setTurns([])}>
              New conversation
            </button>
          </div>
        )}
        <div ref={end} />
      </div>

      <form className="chat-form" onSubmit={submit}>
        <textarea
          ref={input}
          rows={2}
          aria-label="Question"
          placeholder="Ask a question…  (Enter to send, Shift+Enter for a new line)"
          value={question}
          onChange={(e) => setQuestion(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === 'Enter' && !e.shiftKey) {
              e.preventDefault();
              send(question);
            }
          }}
        />
        <div className="chat-controls">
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
          <button type="submit" className="primary" disabled={ask.isPending || !question.trim()}>
            Send
          </button>
        </div>
        <small className="muted">{MODE_HINT[mode]}</small>
      </form>
    </>
  );
}
