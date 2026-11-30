import { parseSnippet } from '../../domain/snippet';

/** Renders a search snippet as text nodes plus <mark> elements: no HTML injection possible. */
export function Snippet({ value }: { value: string }) {
  return (
    <p className="snippet">
      {parseSnippet(value).map((part, i) =>
        part.highlight ? <mark key={i}>{part.text}</mark> : <span key={i}>{part.text}</span>,
      )}
    </p>
  );
}
