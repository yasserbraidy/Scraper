import { useEffect, useState } from 'react';
import { Icon } from '../common';
import { useAssistant } from './context';

const SEEN = 'scraper.assistant.nudge.v1';

/**
 * The floating "Ask AI" button. A speech bubble points at it once per browser session (after a short delay) so new users notice
 * it; the button also pulses until it has been opened for the first time.
 */
export function Launcher() {
  const { open, show } = useAssistant();
  const [bubble, setBubble] = useState(false);

  useEffect(() => {
    if (open || window.sessionStorage.getItem(SEEN)) return;
    const t = setTimeout(() => setBubble(true), 1500);
    return () => clearTimeout(t);
  }, [open]);

  if (open) return null;

  function dismiss() {
    window.sessionStorage.setItem(SEEN, '1');
    setBubble(false);
  }

  return (
    <div className="launcher">
      {bubble && (
        <div className="launcher-bubble" role="status">
          <button type="button" className="icon-btn" onClick={dismiss} aria-label="Dismiss the tip">
            <Icon name="close" />
          </button>
          <strong>Ask about the crawled jobs</strong>
          <span>Questions with cited answers, keyword search and a map of how companies and skills connect.</span>
        </div>
      )}
      <button
        type="button"
        className="chat-fab primary pulse"
        data-tip="Ask, search or explore the graph"
        onClick={() => {
          dismiss();
          show();
        }}
        aria-label="Open the AI assistant"
      >
        <Icon name="spark" />
        Ask AI
      </button>
    </div>
  );
}
