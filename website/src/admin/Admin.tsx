import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { ApiError, getStats, signIn, signOut, type Stats } from './api'
import { BarList, DailyChart, type Metric } from './Charts'

const RANGES = [
  { days: 7, label: '7 gün' },
  { days: 30, label: '30 gün' },
  { days: 90, label: '90 gün' },
  { days: 365, label: '1 yıl' },
] as const

const nf = new Intl.NumberFormat('tr-TR')
const regions = new Intl.DisplayNames(['tr'], { type: 'region' })

const DEVICE: Record<string, string> = { desktop: 'Masaüstü', mobile: 'Telefon', tablet: 'Tablet' }
const SYSTEM: Record<string, string> = { mac: 'macOS', windows: 'Windows', ios: 'iOS', android: 'Android', linux: 'Linux', other: 'Diğer' }
const LANGUAGE: Record<string, string> = { tr: 'Türkçe', en: 'İngilizce' }

function countryName(code: string): string {
  if (code === 'ZZ') return 'Bilinmiyor'
  try { return regions.of(code) ?? code } catch { return code }
}

function flag(code: string): string {
  if (!/^[A-Z]{2}$/.test(code) || code === 'ZZ') return '🌐'
  return String.fromCodePoint(...[...code].map((c) => 0x1f1e6 + c.charCodeAt(0) - 65))
}

type View = { state: 'loading' } | { state: 'signed-out' } | { state: 'error' } | { state: 'ready'; stats: Stats }

export function Admin() {
  const [days, setDays] = useState<number>(30)
  const [view, setView] = useState<View>({ state: 'loading' })
  const [busy, setBusy] = useState(false)

  const fetchStats = useCallback((range: number) => getStats(range).then(
    (stats) => setView({ state: 'ready', stats }),
    (error: unknown) => setView({ state: error instanceof ApiError && error.status === 401 ? 'signed-out' : 'error' }),
  ), [])

  useEffect(() => { void fetchStats(days) }, [days, fetchStats])

  const load = async (range: number) => {
    setBusy(true)
    await fetchStats(range)
    setBusy(false)
  }

  if (view.state === 'loading') return <p className="center muted" role="status">Yükleniyor…</p>
  if (view.state === 'signed-out') return <Login onDone={() => load(days)} />
  if (view.state === 'error') {
    return (
      <div className="center">
        <p>İstatistikler alınamadı. Sunucudaki <code>api</code> klasörü yüklü mü?</p>
        <button className="btn" onClick={() => load(days)}>Tekrar dene</button>
      </div>
    )
  }

  const leave = async () => {
    try { await signOut() } catch { /* the session ends on its own after eight hours */ }
    setView({ state: 'signed-out' })
  }

  return (
    <div className="wrap">
      <header className="bar">
        <h1><img src="/icon-256.png" alt="" width="36" height="36" />Miploo <span>İstatistikler</span></h1>
        <div className="bar__end">
          <div className="seg" role="group" aria-label="Tarih aralığı">
            {RANGES.map((r) => (
              <button key={r.days} aria-pressed={days === r.days} onClick={() => setDays(r.days)}>{r.label}</button>
            ))}
          </div>
          <button className="btn btn--quiet" onClick={() => load(days)} disabled={busy}>{busy ? 'Yenileniyor…' : 'Yenile'}</button>
          <button className="btn btn--quiet" onClick={leave}>Çıkış</button>
        </div>
      </header>
      <Dashboard stats={view.stats} />
    </div>
  )
}

function Login({ onDone }: { onDone: () => void }) {
  const [password, setPassword] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!password || busy) return
    setBusy(true)
    setError('')
    try {
      await signIn(password)
      onDone()
    } catch (err) {
      const status = err instanceof ApiError ? err.status : 0
      setError(
        status === 401 ? 'Şifre yanlış.'
          : status === 429 ? 'Çok fazla deneme oldu. 15 dakika sonra tekrar dene.'
            : status === 503 ? 'Panel henüz kurulmamış: sunucuda config.php yok.'
              : 'Giriş yapılamadı. Bağlantını kontrol edip tekrar dene.',
      )
    } finally {
      setBusy(false)
    }
  }

  return (
    <form className="login" onSubmit={submit}>
      <img src="/icon-256.png" alt="" width="72" height="72" />
      <h1>Miploo <span>İstatistikler</span></h1>
      <label htmlFor="pw">Şifre</label>
      <input id="pw" type="password" autoComplete="current-password" autoFocus value={password}
        onChange={(e) => setPassword(e.target.value)} aria-describedby={error ? 'pw-error' : undefined} />
      {error && <p id="pw-error" className="login__error" role="alert">{error}</p>}
      <button className="btn btn--main" disabled={busy || !password}>{busy ? 'Giriş yapılıyor…' : 'Giriş yap'}</button>
    </form>
  )
}

function change(now: number, before: number): string {
  if (before === 0) return now === 0 ? 'Önceki dönemle aynı' : 'Önceki dönemde kayıt yok'
  const pct = Math.round(((now - before) / before) * 100)
  if (pct === 0) return 'Önceki dönemle aynı'
  return `${pct > 0 ? '▲' : '▼'} %${Math.abs(pct)} önceki döneme göre`
}

function Tile({ label, value, note }: { label: string; value: string; note: string }) {
  return (
    <li className="tile">
      <span className="tile__label">{label}</span>
      <strong className="tile__value">{value}</strong>
      <span className="tile__note">{note}</span>
    </li>
  )
}

function Dashboard({ stats }: { stats: Stats }) {
  const [metric, setMetric] = useState<Metric>('visitors')
  const { totals: t, previous: p } = stats
  const rate = (x: { clickers: number; visitors: number }) => (x.visitors ? (x.clickers / x.visitors) * 100 : 0)
  const empty = t.views === 0 && t.clicks === 0

  return (
    <main>
      <ul className="tiles">
        <Tile label="Tekil ziyaretçi" value={nf.format(t.visitors)} note={change(t.visitors, p.visitors)} />
        <Tile label="Sayfa görüntüleme" value={nf.format(t.views)} note={change(t.views, p.views)} />
        <Tile label="İndir düğmesi tıklaması" value={nf.format(t.clicks)} note={change(t.clicks, p.clicks)} />
        <Tile label="Tıklama oranı" value={`%${rate(t).toFixed(1).replace('.', ',')}`} note="Ziyaretçilerin indir düğmesine basan kısmı" />
      </ul>

      <section className="card">
        <div className="card__head">
          <h2>Günlere göre</h2>
          <div className="seg" role="group" aria-label="Gösterilen ölçü">
            {([['visitors', 'Tekil ziyaretçi'], ['views', 'Görüntüleme'], ['clicks', 'Tıklama']] as const).map(([k, label]) => (
              <button key={k} aria-pressed={metric === k} onClick={() => setMetric(k)}>{label}</button>
            ))}
          </div>
        </div>
        {empty ? <p className="muted">Bu aralıkta henüz kayıt yok.</p> : <DailyChart series={stats.series} metric={metric} />}
      </section>

      <div className="cols">
        <section className="card">
          <div className="card__head"><h2>Ülkeler</h2><span className="muted">Tekil ziyaretçi · tıklama</span></div>
          <BarList
            rows={stats.countries.map((c) => ({ key: c.name, label: `${flag(c.name)} ${countryName(c.name)}`, value: c.visitors, extra: nf.format(c.clicks ?? 0) }))}
            empty="Henüz ülke verisi yok." extraLabel="Tıklama" />
        </section>

        <div className="stack">
          <section className="card">
            <div className="card__head"><h2>İndir düğmeleri</h2><span className="muted">Tıklama</span></div>
            <BarList
              rows={[
                { key: 'mac', label: 'Mac için indir', value: t.mac, color: 'var(--series-1)' },
                { key: 'windows', label: 'Windows için indir', value: t.windows, color: 'var(--series-2)' },
              ]}
              empty="Henüz tıklama yok." />
          </section>
          <section className="card">
            <div className="card__head"><h2>Nereden geldiler</h2><span className="muted">Tekil ziyaretçi</span></div>
            <BarList rows={stats.referrers.map((r) => ({ key: r.name, label: r.name, value: r.visitors }))}
              empty="Başka bir siteden gelen yok. Doğrudan gelenler burada görünmez." />
          </section>
          <section className="card">
            <div className="card__head"><h2>İşletim sistemi</h2><span className="muted">Tekil ziyaretçi</span></div>
            <BarList rows={stats.systems.map((r) => ({ key: r.name, label: SYSTEM[r.name] ?? r.name, value: r.visitors }))} empty="Henüz kayıt yok." />
          </section>
          <section className="card">
            <div className="card__head"><h2>Cihaz ve dil</h2><span className="muted">Tekil ziyaretçi</span></div>
            <BarList
              rows={[
                ...stats.devices.map((r) => ({ key: `d-${r.name}`, label: DEVICE[r.name] ?? r.name, value: r.visitors })),
                ...stats.languages.map((r) => ({ key: `l-${r.name}`, label: `Dil: ${LANGUAGE[r.name] ?? r.name}`, value: r.visitors })),
              ]}
              empty="Henüz kayıt yok." />
          </section>
        </div>
      </div>

      <footer className="foot">
        <p>
          Buradaki tıklamalar gerçek indirme sayısı değildir; sitedeki mağaza düğmelerine basılma sayısıdır.
          Gerçek indirmeler App Store Connect ve Microsoft Partner Center’da görünür.
        </p>
        <p>
          Ziyaretçilere çerez bırakılmaz, IP adresi saklanmaz. Ülke verisi:{' '}
          <a href="https://db-ip.com" target="_blank" rel="noopener noreferrer">IP Geolocation by DB-IP</a>.
        </p>
      </footer>
    </main>
  )
}
