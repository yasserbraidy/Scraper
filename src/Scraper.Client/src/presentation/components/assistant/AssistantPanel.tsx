import { useEffect } from 'react';
import { Icon } from '../common';
import { AskTab } from './AskTab';
import { GraphTab } from './GraphTab';
import { SearchTab } from './SearchTab';
import { useAssistant, type AssistantTab } from './context';

const TABS: { id: AssistantTab; label: string; hint: string }[] = [
  { id: 'ask', label: 'Ask', hint: 'Questions in plain words, answered with citations' },
  { id: 'search', label: 'Search', hint: 'Keyword search over every document' },
  { id: 'graph', label: 'Graph', hint: 'Explore how companies, skills and places connect' },
];

/**
 * The assistant docked in its own column on the right: Ask (RAG and GraphRAG answers), Search (keywords) and Graph (relations).
 * It stays mounted while closed so the conversation, the last search and the last graph survive.
 */
export function AssistantPanel() {
  const { open, tab, setTab, hide } = useAssistant();

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && hide();
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, hide]);

  return (
    <aside className="assistant" hidden={!open} aria-label="AI assistant">
      <header className="chat-head">
        <div>
          <strong>
            <Icon name="spark" /> AI assistant
          </strong>
          <small>Everything comes from the crawled pages.</small>
        </div>
        <button type="button" className="icon-btn" onClick={hide} aria-label="Close the assistant" title="Close (Esc)">
          <Icon name="close" />
        </button>
      </header>
      <div className="assistant-tabs" role="tablist">
        {TABS.map((t) => (
          <button key={t.id} type="button" role="tab" aria-selected={tab === t.id} className={tab === t.id ? 'on' : ''} title={t.hint} onClick={() => setTab(t.id)}>
            {t.label}
          </button>
        ))}
      </div>
      <div className="assistant-pane" hidden={tab !== 'ask'}>
        <AskTab active={open && tab === 'ask'} />
      </div>
      <div className="assistant-pane" hidden={tab !== 'search'}>
        <SearchTab />
      </div>
      <div className="assistant-pane" hidden={tab !== 'graph'}>
        <GraphTab visible={open && tab === 'graph'} />
      </div>
    </aside>
  );
}
