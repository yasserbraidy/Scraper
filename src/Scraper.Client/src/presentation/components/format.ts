export function formatDateTime(value: string | null | undefined): string {
  if (!value) return '—';
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString();
}

export function shortId(id: string): string {
  return id.slice(0, 8);
}

export function shortHash(hash: string): string {
  return hash.slice(0, 10);
}
