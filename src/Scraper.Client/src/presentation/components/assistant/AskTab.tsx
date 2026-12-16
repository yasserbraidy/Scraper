import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useAsk, useSites } from '../../../application/hooks';
import type { AskMode } from '../../../domain/models';
import { ApiError } from '../../../infrastructure/api/httpClient';
import { AnswerView } from '../AnswerView';
import { Icon, Loading } from '../common';
import { useConversations } from './conversations';
import { ASK_SUGGESTIONS, useSuggestions } from './suggestions';
import { Suggestions } from './SuggestionList';

const MODE_HINT: Record<AskMode, string> = {
  rag: 'RAG finds the most relevant passages and answers from them.',
  graph: 'GraphRAG follows links between companies, skills and places, so it suits multi-step questions.',
};

const when = (t: number) => new Date(t).toLocaleString(undefined, { month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' });

/** The chat: questions answered only from the crawled pages, each claim cited. Conversations are kept in this browser. */
export function AskTab({ active }: { active: boolean }) {
  const [view, setView] = useState<'chat' | 'history'>('chat');
  const [question, setQuestion] = useState('');
  const [mode, setMode] = useState<AskMode>('rag');
  const [site, setSite] = useState('');
  // The conversation being renamed (its title shows as an input) and the name typed so far.
  const [renaming, setRenaming] = useState<{ id: string; title: string } | null>(null);
  const sites = useSites();
  const ask = useAsk();
  const convs = useConversations();
  const [suggestions, shuffle] = useSuggestions(ASK_SUGGESTIONS, 3);
  const input = useRef<HTMLTextAreaElement>(null);
  const end = useRef<HTMLDivElement>(null);
  const next = useRef(1);
  /** Turns whose answer just arrived: only those are "typed" on screen, answers of older turns appear at once. */
  const fresh = useRef(new Set<string>());

  const turns = convs.current?.turns ?? [];

  useEffect(() => {
    if (active && view === 'chat') input.current?.focus();
  }, [active, view]);

  useEffect(() => {
    end.current?.scrollIntoView?.({ block: 'end' });
  }, [turns.length, ask.isPending, view]);

  function send(text: string, m: AskMode = mode) {
    const q = text.trim();
    if (!q || ask.isPending) return;
    const id = Math.max(next.current, ...turns.map((t) => t.id + 1));
    next.current = id + 1;
    const convId = convs.addTurn({ id, question: q, mode: m }, convs.currentId);
    setQuestion('');
    setView('chat');
    ask.mutate(
      { question: q, mode: m, site: m === 'rag' && site ? site : undefined },
      {
        onSuccess: (result) => {
          fresh.current.add(`${convId}-${id}`);
          convs.patchTurn(convId, id, { result });
        },
        onError: (err) => convs.patchTurn(convId, id, { error: err instanceof ApiError || err instanceof Error ? err.message : 'Something went wrong.' }),
      },
    );
  }

  function commitRename() {
    if (renaming) convs.rename(renaming.id, renaming.title);
    setRenaming(null);
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    send(question);
  }

  const last = turns[turns.length - 1];
  const otherMode: AskMode = last?.mode === 'rag' ? 'graph' : 'rag';

  return (
    <>
      <div className="chat-bar">
        <button type="button" className={`small${view === 'history' ? ' on' : ''}`} onClick={() => setView(view === 'history' ? 'chat' : 'history')}>
          <Icon name="queue" />
          History{convs.list.length > 0 ? ` (${convs.list.length})` : ''}
        </button>
        {renaming && view === 'chat' ? (
          <input
            className="chat-title-edit"
            aria-label="Conversation name"
            autoFocus
            maxLength={80}
            value={renaming.title}
            onChange={(e) => setRenaming({ ...renaming, title: e.target.value })}
            onBlur={commitRename}
            onKeyDown={(e) => {
              if (e.key === 'Enter') commitRename();
              if (e.key === 'Escape') setRenaming(null);
            }}
          />
        ) : (
          <span className="chat-title">{view === 'history' ? 'Past conversations' : (convs.current?.title ?? 'New conversation')}</span>
        )}
        {view === 'chat' && convs.current && !renaming && (
          <button
            type="button"
            className="icon-btn"
            aria-label="Rename this conversation"
            title="Rename"
            onClick={() => convs.current && setRenaming({ id: convs.current.id, title: convs.current.title })}
          >
            <Icon name="edit" />
          </button>
        )}
        <button type="button" className="small" onClick={() => {
            convs.startNew();
            shuffle();
            setView('chat');
          }}>
          + New
        </button>
      </div>

      {view === 'history' ? (
        <div className="chat-body">
          {convs.list.length === 0 && <p className="muted">No conversations yet. They are kept in this browser.</p>}
          <ul className="history">
            {convs.list.map((c) => (
              <li key={c.id} className={c.id === convs.currentId ? 'on' : undefined}>
                <button
                  type="button"
                  className="history-open"
                  onClick={() => {
                    convs.open(c.id);
                    setView('chat');
                  }}
                >
                  <strong>{c.title}</strong>
                  <small>
                    {c.turns.length} {c.turns.length === 1 ? 'question' : 'questions'} · {when(c.updatedAt)}
                  </small>
                </button>
                <button
                  type="button"
                  className="icon-btn"
                  aria-label={`Rename “${c.title}”`}
                  title="Rename"
                  onClick={() => {
                    convs.open(c.id);
                    setRenaming({ id: c.id, title: c.title });
                    setView('chat');
                  }}
                >
                  <Icon name="edit" />
                </button>
                <button type="button" className="icon-btn" aria-label={`Delete “${c.title}”`} title="Delete" onClick={() => convs.remove(c.id)}>
                  <Icon name="close" />
                </button>
              </li>
            ))}
          </ul>
          {convs.list.length > 0 && (
            <button type="button" className="small" onClick={convs.clearAll}>
              Delete all conversations
            </button>
          )}
        </div>
      ) : (
        <div className="chat-body" aria-live="polite">
          {turns.length === 0 && (
            <div className="chat-empty">
              <p>Ask about jobs, companies, skills or places. Answers come only from the crawled pages.</p>
              <Suggestions items={suggestions} onPick={send} onShuffle={shuffle} />
            </div>
          )}
          {turns.map((t) => (
            <div key={t.id} className="chat-turn">
              <p className="chat-q">{t.question}</p>
              {t.result && <AnswerView
                  result={t.result}
                  idPrefix={`chat-${convs.currentId}-${t.id}`}
                  compact
                  typing={fresh.current.has(`${convs.currentId}-${t.id}`)}
                  onTyped={() => fresh.current.delete(`${convs.currentId}-${t.id}`)}
                />}
              {t.error && !t.result && (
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
            </div>
          )}
          <div ref={end} />
        </div>
      )}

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
        <div className="chat-controls ask-controls">
          <div role="group" aria-label="Answer mode" className="segmented">
            <button type="button" className={mode === 'rag' ? 'on' : ''} aria-pressed={mode === 'rag'} onClick={() => setMode('rag')}>
              RAG
            </button>
            <button type="button" className={mode === 'graph' ? 'on' : ''} aria-pressed={mode === 'graph'} onClick={() => setMode('graph')}>
              GraphRAG
            </button>
          </div>
          {/* Always present so switching mode never changes the layout; sites only narrow RAG. */}
          <span className="select-wrap" title={mode === 'graph' ? 'GraphRAG searches all sites' : 'Limit the answer to one site'}>
            <select aria-label="Site" value={mode === 'graph' ? '' : site} disabled={mode === 'graph'} onChange={(e) => setSite(e.target.value)}>
              <option value="">All sites</option>
              {(sites.data ?? []).map((s) => (
                <option key={s.key} value={s.key}>
                  {s.name}
                </option>
              ))}
            </select>
          </span>
          <button type="submit" className="primary" disabled={ask.isPending || !question.trim()}>
            Send
          </button>
        </div>
        <small className="muted">{MODE_HINT[mode]}</small>
      </form>
    </>
  );
}
