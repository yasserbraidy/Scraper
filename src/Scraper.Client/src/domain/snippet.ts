export interface SnippetPart {
  text: string;
  highlight: boolean;
}

const MARK_RE = /(<mark>|<\/mark>)/g;

/**
 * Splits an API snippet (HTML-escaped text with <mark>…</mark> around matches) into plain-text parts.
 * Entities are decoded with a DOMParser, so the result is only ever rendered as text, never as HTML.
 */
export function parseSnippet(snippet: string): SnippetPart[] {
  const parts: SnippetPart[] = [];
  let highlight = false;
  for (const token of snippet.split(MARK_RE)) {
    if (token === '<mark>') highlight = true;
    else if (token === '</mark>') highlight = false;
    else if (token) parts.push({ text: decodeEntities(token), highlight });
  }
  return parts;
}

function decodeEntities(value: string): string {
  if (!value.includes('&')) return value;
  // Wrapped in a span so the parser keeps leading/trailing whitespace (it drops it before <body> content).
  const doc = new DOMParser().parseFromString(`<span>${value}</span>`, 'text/html');
  return doc.body.textContent ?? value;
}
