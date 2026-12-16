import { useEffect, useRef } from 'react';

/**
 * An embedding drawn as a heat map, one pixel per dimension (teal = positive, orange = negative, stronger = larger).
 * Similar texts get similar patterns; this is what the model "sees" instead of words.
 */
export function VectorStrip({ values, cols = 64, label }: { values: number[]; cols?: number; label?: string }) {
  const ref = useRef<HTMLCanvasElement>(null);
  const rows = Math.max(1, Math.ceil(values.length / cols));

  useEffect(() => {
    const canvas = ref.current;
    const ctx = canvas?.getContext('2d');
    if (!canvas || !ctx) return;
    canvas.width = cols;
    canvas.height = rows;
    const sorted = values.map(Math.abs).sort((a, b) => a - b);
    const max = sorted[Math.floor(sorted.length * 0.98)] || 1;
    const img = ctx.createImageData(cols, rows);
    for (let i = 0; i < cols * rows; i++) {
      const v = values[i];
      const t = v === undefined ? 0 : Math.min(Math.abs(v) / max, 1);
      const [r, g, b] = v !== undefined && v < 0 ? [249, 115, 22] : [15, 118, 110];
      img.data[i * 4] = r;
      img.data[i * 4 + 1] = g;
      img.data[i * 4 + 2] = b;
      img.data[i * 4 + 3] = v === undefined ? 0 : Math.round(30 + t * 225);
    }
    ctx.putImageData(img, 0, 0);
  }, [values, cols, rows]);

  return (
    <figure className="vector-strip">
      <canvas ref={ref} role="img" aria-label={label ?? 'Embedding vector heat map'} style={{ aspectRatio: `${cols} / ${rows}` }} />
      {label && <figcaption>{label}</figcaption>}
    </figure>
  );
}
