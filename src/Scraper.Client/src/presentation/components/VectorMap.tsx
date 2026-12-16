import { useMemo, useState } from 'react';
import type { MapPoint } from '../../domain/models';

const W = 720;
const H = 440;
const PAD = 28;

const hue = (i: number, n: number) => `hsl(${(Math.round((i * 360) / Math.max(n, 1)) + 170) % 360} 62% 46%)`;

/**
 * Every embedded chunk as a dot, placed so that chunks with similar meaning sit close together (a 2D projection of 1536 numbers).
 * Colour = site. Hover for the page, click to select, click a legend entry to isolate a site; `highlight` rings the chunks a question retrieved.
 */
export function VectorMap({
  points,
  explained,
  highlight,
  selected,
  onSelect,
}: {
  points: MapPoint[];
  explained?: [number, number];
  highlight?: string[];
  selected?: string | null;
  onSelect?: (id: string) => void;
}) {
  const [hover, setHover] = useState<string | null>(null);
  const [isolated, setIsolated] = useState<string | null>(null);

  const { sx, sy } = useMemo(() => {
    const xs = points.map((p) => p.x);
    const ys = points.map((p) => p.y);
    const [minX, maxX, minY, maxY] = [Math.min(...xs), Math.max(...xs), Math.min(...ys), Math.max(...ys)];
    return {
      sx: (x: number) => PAD + ((x - minX) / (maxX - minX || 1)) * (W - PAD * 2),
      sy: (y: number) => H - PAD - ((y - minY) / (maxY - minY || 1)) * (H - PAD * 2),
    };
  }, [points]);

  const sites = useMemo(() => {
    const counts = new Map<string, number>();
    for (const p of points) counts.set(p.site, (counts.get(p.site) ?? 0) + 1);
    return [...counts.entries()].sort((a, b) => b[1] - a[1]);
  }, [points]);
  const color = (site: string) => hue(sites.findIndex(([s]) => s === site), sites.length);
  const hl = useMemo(() => new Set(highlight ?? []), [highlight]);
  const focus = hl.size > 0 || !!isolated || !!selected;
  const hovered = hover ? points.find((p) => p.id === hover) : undefined;

  function opacity(p: MapPoint) {
    if (p.id === selected || hl.has(p.id)) return 1;
    if (isolated) return p.site === isolated ? 0.9 : 0.07;
    return focus ? 0.16 : 0.65;
  }

  return (
    <div className="vector-map">
      <div className="vector-map-canvas">
        <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label={`2D map of ${points.length} embedded chunks coloured by site`}>
          <line x1={PAD} y1={H - PAD} x2={W - PAD} y2={H - PAD} className="axis" />
          <line x1={PAD} y1={PAD} x2={PAD} y2={H - PAD} className="axis" />
          <text x={W / 2} y={H - 8} textAnchor="middle" className="axis-label">
            axis 1{explained ? ` · ${(explained[0] * 100).toFixed(1)}% of the variation` : ''}
          </text>
          <text x={10} y={H / 2} textAnchor="middle" transform={`rotate(-90 10 ${H / 2})`} className="axis-label">
            axis 2{explained ? ` · ${(explained[1] * 100).toFixed(1)}%` : ''}
          </text>
          {points.map((p, i) => {
            const strong = p.id === selected || hl.has(p.id);
            return (
              <g key={p.id}>
                {strong && <circle cx={sx(p.x)} cy={sy(p.y)} r={7} className="dot-ring" fill="none" stroke={color(p.site)} />}
                <circle
                  cx={sx(p.x)}
                  cy={sy(p.y)}
                  r={strong ? 6 : 3.3}
                  fill={color(p.site)}
                  opacity={opacity(p)}
                  className="dot"
                  style={{ animationDelay: `${Math.min(i, 400) * 2}ms` }}
                  stroke={strong ? 'var(--text)' : 'none'}
                  strokeWidth={strong ? 2 : 0}
                  onMouseEnter={() => setHover(p.id)}
                  onMouseLeave={() => setHover(null)}
                  onClick={() => onSelect?.(p.id)}
                />
              </g>
            );
          })}
        </svg>
        {hovered && (
          <div className="vector-tip" style={{ left: `${(sx(hovered.x) / W) * 100}%`, top: `${(sy(hovered.y) / H) * 100}%` }}>
            <strong>{hovered.heading || hovered.site}</strong>
            <span>{hovered.url}</span>
          </div>
        )}
      </div>
      <div className="vector-legend" role="group" aria-label="Sites">
        {sites.map(([site, n]) => (
          <button key={site} type="button" className={isolated === site ? 'on' : ''} aria-pressed={isolated === site} onClick={() => setIsolated(isolated === site ? null : site)}>
            <i style={{ background: color(site) }} />
            {site} <small>{n}</small>
          </button>
        ))}
      </div>
    </div>
  );
}
