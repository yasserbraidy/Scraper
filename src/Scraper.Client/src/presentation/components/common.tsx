import type { ReactNode } from 'react';
import { ApiError } from '../../infrastructure/api/httpClient';
import type { Paged } from '../../domain/models';

export function Loading({ label = 'Loading…' }: { label?: string }) {
  return (
    <p className="muted" role="status">
      {label}
    </p>
  );
}

export function ErrorBox({ error }: { error: unknown }) {
  const message =
    error instanceof ApiError || error instanceof Error ? error.message : 'Something went wrong.';
  return (
    <p className="alert alert-error" role="alert">
      {message}
    </p>
  );
}

export function Empty({ children }: { children: ReactNode }) {
  return <p className="muted empty">{children}</p>;
}

export function Badge({ tone, children }: { tone: 'ok' | 'warn' | 'bad' | 'info' | 'neutral'; children: ReactNode }) {
  return <span className={`badge badge-${tone}`}>{children}</span>;
}

export function Pager<T>({ data, onPage }: { data: Paged<T>; onPage: (page: number) => void }) {
  if (data.totalPages <= 1) return null;
  return (
    <nav className="pager" aria-label="Pagination">
      <button type="button" disabled={data.page <= 1} onClick={() => onPage(data.page - 1)}>
        ← Prev
      </button>
      <span>
        Page {data.page} of {data.totalPages} · {data.totalCount} total
      </span>
      <button type="button" disabled={data.page >= data.totalPages} onClick={() => onPage(data.page + 1)}>
        Next →
      </button>
    </nav>
  );
}
