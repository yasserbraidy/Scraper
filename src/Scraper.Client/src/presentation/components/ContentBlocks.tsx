import type { ContentBlock } from '../../domain/models';

function Heading({ level, text }: { level: number; text: string }) {
  // The page title is the h1; content headings start one level lower.
  const clamped = Math.min(Math.max(level + 1, 2), 6);
  const Tag = `h${clamped}` as 'h2' | 'h3' | 'h4' | 'h5' | 'h6';
  return <Tag>{text}</Tag>;
}

export function ContentBlocks({ blocks }: { blocks: ContentBlock[] }) {
  if (blocks.length === 0) return <p className="muted">No content blocks.</p>;
  return (
    <div className="blocks">
      {blocks.map((block, i) => {
        switch (block.type) {
          case 'Heading':
            return <Heading key={i} level={block.level ?? 2} text={block.text ?? ''} />;
          case 'Paragraph':
            return <p key={i}>{block.text}</p>;
          case 'List': {
            const items = (block.items ?? []).map((item, j) => <li key={j}>{item}</li>);
            return block.ordered ? <ol key={i}>{items}</ol> : <ul key={i}>{items}</ul>;
          }
          case 'Table':
            return (
              <div key={i} className="table-wrap">
                <table>
                  {block.headers && block.headers.length > 0 && (
                    <thead>
                      <tr>
                        {block.headers.map((h, j) => (
                          <th key={j}>{h}</th>
                        ))}
                      </tr>
                    </thead>
                  )}
                  <tbody>
                    {(block.rows ?? []).map((row, r) => (
                      <tr key={r}>
                        {row.map((cell, c) => (
                          <td key={c}>{cell}</td>
                        ))}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            );
          case 'Code':
            return (
              <pre key={i}>
                <code>{block.text}</code>
              </pre>
            );
          case 'Quote':
            return <blockquote key={i}>{block.text}</blockquote>;
          default:
            return null;
        }
      })}
    </div>
  );
}
