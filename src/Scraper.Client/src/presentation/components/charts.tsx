export interface Series {
  name: string;
  tone: 'ok' | 'bad' | 'warn' | 'accent' | 'info';
  /** The latest value, shown next to the name in the legend. */
  value?: number;
}

const W = 600;
const H = 150;

export function Legend({ series }: { series: Series[] }) {
  return (
    <div className="legend">
      {series.map((s) => (
        <span key={s.name}>
          <i className={`dot dot-${s.tone}`} />
          {s.name}
          {s.value !== undefined && <b className="legend-value">{s.value}</b>}
        </span>
      ))}
    </div>
  );
}

/** Stacked bars: one column per bucket, one segment per series. Pure SVG, no chart dependency. */
export function StackedBars({ data, series, caption }: { data: { values: number[] }[]; series: Series[]; caption: [string, string] }) {
  const totals = data.map((d) => d.values.reduce((a, b) => a + b, 0));
  const max = Math.max(1, ...totals);
  const slot = W / Math.max(data.length, 1);
  const bar = Math.max(slot - 3, 1);
  return (
    <div className="chart">
      <svg viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" role="img" aria-label="Throughput chart">
        {[0.25, 0.5, 0.75].map((f) => (
          <line key={f} x1={0} x2={W} y1={H * f} y2={H * f} className="grid" />
        ))}
        {data.map((d, i) => {
          let y = H;
          return (
            <g key={i}>
              {d.values.map((v, k) => {
                const h = (v / max) * (H - 6);
                y -= h;
                return v > 0 ? <rect key={k} x={i * slot + 1.5} y={y} width={bar} height={h} rx={2} className={`fill-${series[k]?.tone}`} /> : null;
              })}
            </g>
          );
        })}
      </svg>
      <div className="axis">
        <span>{caption[0]}</span>
        <span>peak {max}/bucket</span>
        <span>{caption[1]}</span>
      </div>
    </div>
  );
}

/** Line chart with a shared y-axis. */
export function Lines({ data, series, caption }: { data: number[][]; series: Series[]; caption: [string, string] }) {
  const max = Math.max(1, ...data.flat());
  const step = data.length > 1 ? W / (data.length - 1) : W;
  const path = (k: number) =>
    data.map((row, i) => `${i === 0 ? 'M' : 'L'}${(i * step).toFixed(1)},${(H - 4 - ((row[k] ?? 0) / max) * (H - 12)).toFixed(1)}`).join(' ');
  return (
    <div className="chart">
      <span className="chart-y chart-y-top">{max}</span>
      <span className="chart-y chart-y-bottom">0</span>
      <svg viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" role="img" aria-label="Queue chart">
        {[0.25, 0.5, 0.75].map((f) => (
          <line key={f} x1={0} x2={W} y1={H * f} y2={H * f} className="grid" />
        ))}
        {data.length > 1 &&
          series.map((s, k) => <path key={s.name} d={path(k)} className={`stroke-${s.tone}`} fill="none" strokeWidth={2.5} vectorEffect="non-scaling-stroke" />)}
      </svg>
      <div className="axis">
        <span>{caption[0]}</span>
        <span>{caption[1]}</span>
      </div>
    </div>
  );
}
