import { Icon } from '../common';

/** A few clickable example inputs and a button to draw new ones. */
export function Suggestions({ items, onPick, onShuffle, intro }: { items: string[]; onPick: (s: string) => void; onShuffle: () => void; intro?: string }) {
  return (
    <div className="suggestions">
      <div className="suggestions-head">
        <span>{intro ?? 'Try one of these'}</span>
        <button type="button" className="small" onClick={onShuffle} title="Show different examples">
          <Icon name="retry" />
          Shuffle
        </button>
      </div>
      {items.map((s) => (
        <button key={s} type="button" className="chip-btn" onClick={() => onPick(s)}>
          {s}
        </button>
      ))}
    </div>
  );
}
