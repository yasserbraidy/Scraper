import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useLocation } from 'react-router-dom';
import { useAsk, useSites } from '../../application/hooks';
import type { AskMode, AskResponse } from '../../domain/models';
import { ApiError } from '../../infrastructure/api/httpClient';
import { AnswerView } from './AnswerView';
import { Icon, Loading } from './common';

interface Turn {
  id: number;
  question: string;
  result?: AskResponse;
  error?: string;
}

const SUGGESTIONS = ['Which Arbeitnow jobs need Kubernetes?', 'What does Camunda want in a Senior SRE?', 'Which companies hire in Berlin?'];

/**
 * A chat popup docked to the right edge of every page. The conversation lives here (not in a page), so it survives navigation.
 * The panel is as wide as its content, within a minimum and a maximum.
 */
export function ChatDock() {
  const [open, setOpen] = useState(false);
  const [turns, setTurns] = useState<Turn[]>([]);
  const [question, setQuestion] = useState('');
  const [mode, setMode] = useState<AskMode>('rag');
  const [site, setSite] = useState('');
  const sites = useSites();
  const ask = useAsk();
  const next = useRef(1);
  const input = useRef<HTMLTextAreaElement>(null);
  const end = useRef<HTMLDivElement>(null);
  const { pathname } = useLocation();

  useEffect(() => {
    if (open) input.current?.focus();
  }, [open]);

  useEffect(() => {
    end.current?.scrollIntoView?.({ block: 'end' });
  }, [turns, ask.isPending]);

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && setOpen(false);
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open]);

  // The Ask page is the full version of this chat.
  if (pathname === '/ask') return null;

  function send(text: string) {
    const q = text.trim();
    if (!q || ask.isPending) return;
    const id = next.current++;
    setTurns((t) => [...t, { id, question: q }]);
    setQuestion('');
    ask.mutate(
      { question: q, mode, site: mode === 'rag' && site ? site : undefined },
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

  if (!open) {
    return (
      <button type="button" className="chat-fab primary" onClick={() => setOpen(true)} aria-label="Open the AI chat">
        <Icon name="chat" />
        Ask AI
      </button>
    );
  }

  return (
    <aside className="chat-dock" role="dialog" aria-label="AI chat">
      <header className="chat-head">
        <div>
          <strong>Ask the crawled data</strong>
          <small>Every answer cites its sources.</small>
        </div>
        <div className="chat-head-actions">
          {turns.length > 0 && (
            <button type="button" className="small" onClick={() => setTurns([])} title="Start a new conversation">
              Clear
            </button>
          )}
          <button type="button" className="icon-btn" onClick={() => setOpen(false)} aria-label="Close the chat" title="Close (Esc)">
            <Icon name="close" />
          </button>
        </div>
      </header>

      <div className="chat-body" aria-live="polite">
        {turns.length === 0 && (
          <div className="chat-empty">
            <p>Ask about jobs, companies, skills or places. Try:</p>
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
      </form>
    </aside>
  );
}
