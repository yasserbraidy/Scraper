import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { Navigate } from 'react-router-dom';

export type AssistantTab = 'ask' | 'search' | 'graph';

interface AssistantState {
  open: boolean;
  tab: AssistantTab;
  /** Opens the panel, optionally on a given tab. */
  show(tab?: AssistantTab): void;
  hide(): void;
  toggle(): void;
  setTab(tab: AssistantTab): void;
}

const AssistantContext = createContext<AssistantState | null>(null);

/** Holds whether the docked assistant is open and which tab it shows, so any page can open it. */
export function AssistantProvider({ children }: { children: ReactNode }) {
  const [open, setOpen] = useState(false);
  const [tab, setTab] = useState<AssistantTab>('ask');
  const show = useCallback((t?: AssistantTab) => {
    if (t) setTab(t);
    setOpen(true);
  }, []);
  const hide = useCallback(() => setOpen(false), []);
  const toggle = useCallback(() => setOpen((o) => !o), []);
  const value = useMemo(() => ({ open, tab, show, hide, toggle, setTab }), [open, tab, show, hide, toggle]);
  return <AssistantContext.Provider value={value}>{children}</AssistantContext.Provider>;
}

export function useAssistant(): AssistantState {
  const ctx = useContext(AssistantContext);
  if (!ctx) throw new Error('useAssistant must be used inside <AssistantProvider>');
  return ctx;
}

/** Old page URLs (/ask, /search, /graph) now open the assistant on that tab and land on the dashboard. */
export function OpenAssistant({ tab }: { tab: AssistantTab }) {
  const { show } = useAssistant();
  useEffect(() => show(tab), [show, tab]);
  return <Navigate to="/" replace />;
}
