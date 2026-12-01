import { useState } from 'react';
import { useDocumentDiff } from '../../application/hooks';
import type { DocumentVersionSummary } from '../../domain/models';
import { Badge, Empty, ErrorBox, Loading, Panel } from './common';

/** Compare two versions of a document: changed fields first, then a block-level diff. */
export function DiffPanel({ id, versions, initialTo }: { id: string; versions: DocumentVersionSummary[]; initialTo?: number }) {
  const numbers = versions.map((v) => v.versionNo).sort((a, b) => a - b);
  const latest = numbers[numbers.length - 1];
  const [to, setTo] = useState<number>(initialTo && numbers.includes(initialTo) ? initialTo : latest);
  const previous = numbers[Math.max(numbers.indexOf(to) - 1, 0)];
  const [from, setFrom] = useState<number | null>(null);
  const effectiveFrom = from !== null && from < to ? from : previous;
  const [onlyChanges, setOnlyChanges] = useState(true);

  const diff = useDocumentDiff(id, effectiveFrom, to, numbers.length > 1);

  return (
    <Panel
      title="Compare versions"
      subtitle="What changed in the cleaned content between two crawls."
      flush
      actions={
        <span className="inline-form">
          <label>
            From
            <select value={effectiveFrom} onChange={(e) => setFrom(Number(e.target.value))}>
              {numbers.filter((n) => n < to).map((n) => (
                <option key={n} value={n}>
                  v{n}
                </option>
              ))}
            </select>
          </label>
          <label>
            To
            <select
              value={to}
              onChange={(e) => {
                setTo(Number(e.target.value));
                setFrom(null);
              }}
            >
              {numbers.filter((n) => n > numbers[0]).map((n) => (
                <option key={n} value={n}>
                  v{n}
                </option>
              ))}
            </select>
          </label>
        </span>
      }
    >
      {diff.isLoading && <Loading />}
      {diff.error ? <ErrorBox error={diff.error} /> : null}
      {diff.data && (
        <>
          <div className="toolbar">
            <div className="diff-summary">
              <Badge tone="ok">+{diff.data.added} added</Badge>
              <Badge tone="bad">−{diff.data.removed} removed</Badge>
              <Badge tone="neutral">{diff.data.fields.length} field(s) changed</Badge>
            </div>
            <label style={{ flexDirection: 'row', alignItems: 'center' }}>
              <input type="checkbox" checked={onlyChanges} onChange={(e) => setOnlyChanges(e.target.checked)} />
              Only show changes
            </label>
          </div>
          {diff.data.titleBefore !== diff.data.titleAfter && (
            <div className="field-diff">
              <strong>title</strong>
              <span className="before">{diff.data.titleBefore}</span>
              <span>→</span>
              <span className="after">{diff.data.titleAfter}</span>
            </div>
          )}
          {diff.data.fields.map((f) => (
            <div key={f.name} className="field-diff">
              <strong>{f.name}</strong>
              <span className="before">{f.before ?? '—'}</span>
              <span>→</span>
              <span className="after">{f.after ?? '—'}</span>
            </div>
          ))}
          <div className="diff">
            {diff.data.blocks
              .filter((b) => !onlyChanges || b.kind !== 'Same')
              .map((b, i) => (
                <div key={i} className={`diff-line diff-${b.kind}`}>
                  <span>{b.kind === 'Added' ? '+' : b.kind === 'Removed' ? '−' : ' '}</span>
                  <span>
                    <span className="diff-tag">{b.blockType}</span>
                    {b.text}
                  </span>
                </div>
              ))}
            {diff.data.added + diff.data.removed === 0 && diff.data.fields.length === 0 && <Empty icon="docs">No differences between these versions.</Empty>}
          </div>
        </>
      )}
    </Panel>
  );
}
