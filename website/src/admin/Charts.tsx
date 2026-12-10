import { useMemo, useState } from 'react'
import type { Day } from './api'

export type Metric = 'visitors' | 'views' | 'clicks'

const nf = new Intl.NumberFormat('tr-TR')
const dayFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'short' })
const longFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long', weekday: 'long' })
const date = (iso: string) => new Date(`${iso}T12:00:00`)

type Bucket = Day & { label: string; title: string }

/** Past ninety days the columns get too thin to read: show weeks instead. */
function buckets(series: Day[]): Bucket[] {
  if (series.length <= 90) {
    return series.map((d) => ({ ...d, label: dayFmt.format(date(d.day)), title: longFmt.format(date(d.day)) }))
  }
  const out: Bucket[] = []
  for (let i = 0; i < series.length; i += 7) {
    const week = series.slice(i, i + 7)
    const sum = (k: Metric) => week.reduce((n, d) => n + d[k], 0)
    const first = dayFmt.format(date(week[0].day))
    out.push({
      day: week[0].day, views: sum('views'), visitors: sum('visitors'), clicks: sum('clicks'),
      label: first, title: `${first} – ${dayFmt.format(date(week[week.length - 1].day))} haftası`,
    })
  }
  return out
}

function niceMax(v: number): number {
  if (v <= 4) return 4
  const pow = 10 ** Math.floor(Math.log10(v))
  const step = [1, 2, 4, 5, 10].find((m) => m * pow >= v) ?? 10
  return step * pow
}

const W = 1000
const H = 260
const PAD = { l: 44, r: 8, t: 12, b: 28 }

export function DailyChart({ series, metric }: { series: Day[]; metric: Metric }) {
  const data = useMemo(() => buckets(series), [series])
  const [hover, setHover] = useState<number | null>(null)
  const max = niceMax(Math.max(...data.map((d) => d[metric]), 1))
  const slot = (W - PAD.l - PAD.r) / data.length
  const bar = Math.max(2, Math.min(34, slot - 2))
  const plotH = H - PAD.t - PAD.b
  const y = (v: number) => PAD.t + plotH - (v / max) * plotH
  const every = Math.max(1, Math.ceil(data.length / 8))
  const active = hover !== null ? data[hover] : null

  return (
    <div className="chart">
      <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Günlere göre sütun grafiği; aynı veriler aşağıdaki tabloda"
        onMouseLeave={() => setHover(null)}>
        {[0, 0.5, 1].map((k) => (
          <g key={k}>
            <line x1={PAD.l} x2={W - PAD.r} y1={y(max * k)} y2={y(max * k)} className="chart__grid" />
            <text x={PAD.l - 8} y={y(max * k) + 4} textAnchor="end" className="chart__tick">{nf.format(max * k)}</text>
          </g>
        ))}
        {data.map((d, i) => {
          const x = PAD.l + i * slot + (slot - bar) / 2
          const h = Math.max(d[metric] > 0 ? 2 : 0, PAD.t + plotH - y(d[metric]))
          const r = Math.min(4, bar / 2, h)
          const top = PAD.t + plotH - h
          return (
            <g key={d.day}>
              {h > 0 && (
                <path className={`chart__bar${hover === i ? ' is-on' : ''}`}
                  d={`M${x},${top + h} V${top + r} Q${x},${top} ${x + r},${top} H${x + bar - r} Q${x + bar},${top} ${x + bar},${top + r} V${top + h} Z`} />
              )}
              {i % every === 0 && <text x={x + bar / 2} y={H - 8} textAnchor="middle" className="chart__tick">{d.label}</text>}
              <rect x={PAD.l + i * slot} y={PAD.t} width={slot} height={plotH} fill="transparent"
                onMouseEnter={() => setHover(i)} onFocus={() => setHover(i)} onBlur={() => setHover(null)}
                tabIndex={0} aria-label={`${d.title}: ${nf.format(d.visitors)} ziyaretçi, ${nf.format(d.views)} görüntüleme, ${nf.format(d.clicks)} tıklama`} />
            </g>
          )
        })}
      </svg>
      {active && hover !== null && (
        <div className="tip" style={{ left: `clamp(100px, ${((PAD.l + (hover + 0.5) * slot) / W) * 100}%, calc(100% - 100px))` }} role="status">
          <strong>{active.title}</strong>
          <span>Tekil ziyaretçi <b>{nf.format(active.visitors)}</b></span>
          <span>Görüntüleme <b>{nf.format(active.views)}</b></span>
          <span>Tıklama <b>{nf.format(active.clicks)}</b></span>
        </div>
      )}
      <details className="table">
        <summary>Tablo olarak göster</summary>
        <table>
          <thead><tr><th scope="col">Tarih</th><th scope="col">Tekil ziyaretçi</th><th scope="col">Görüntüleme</th><th scope="col">Tıklama</th></tr></thead>
          <tbody>
            {[...data].reverse().map((d) => (
              <tr key={d.day}><th scope="row">{d.title}</th><td>{nf.format(d.visitors)}</td><td>{nf.format(d.views)}</td><td>{nf.format(d.clicks)}</td></tr>
            ))}
          </tbody>
        </table>
      </details>
    </div>
  )
}

type BarRow = { key: string; label: string; value: number; extra?: string; color?: string }

/** A ranked list: name, a bar for its share of the largest value, and the number itself. */
export function BarList({ rows, empty, extraLabel }: { rows: BarRow[]; empty: string; extraLabel?: string }) {
  const max = Math.max(...rows.map((r) => r.value), 0)
  if (rows.length === 0 || max === 0) return <p className="muted">{empty}</p>
  const total = rows.reduce((n, r) => n + r.value, 0)
  return (
    <ol className="bars">
      {rows.map((r) => (
        <li key={r.key} title={`${r.label}: ${nf.format(r.value)} (%${Math.round((r.value / total) * 100)})`}>
          <span className="bars__label">{r.label}</span>
          <span className="bars__num">{nf.format(r.value)}</span>
          {extraLabel && <span className="bars__extra" aria-label={extraLabel}>{r.extra}</span>}
          <span className="bars__track" aria-hidden="true">
            <i style={{ width: `${Math.max(1.5, (r.value / max) * 100)}%`, background: r.color }} />
          </span>
        </li>
      ))}
    </ol>
  )
}
