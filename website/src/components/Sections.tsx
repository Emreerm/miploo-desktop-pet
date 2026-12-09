import type { CSSProperties } from 'react'
import type { Lang, Strings } from '../i18n'
import { links } from '../config'
import { Icon } from './Icon'
import { Sprite } from './Sprite'
import { Bubble } from './Bubble'

const YEAR = new Date().getFullYear()

export function Header({ t, lang, setLang }: { t: Strings; lang: Lang; setLang: (l: Lang) => void }) {
  return (
    <header className="top">
      <a className="brand" href="#top" aria-label="Miploo">
        <img src="/icon-256.png" alt="" width="36" height="36" />
        <span>Miploo</span>
      </a>
      <nav className="top__nav">
        <a href="#nasil">{t.nav.how}</a>
        <a href="#ozellikler">{t.nav.features}</a>
      </nav>
      <div className="top__end">
        <div className="lang" role="group" aria-label={t.nav.langLabel}>
          {(['tr', 'en'] as const).map((l, i) => (
            <span key={l}>
              {i > 0 && <span aria-hidden="true"> / </span>}
              <button aria-pressed={lang === l} onClick={() => setLang(l)} lang={l}>{l.toUpperCase()}</button>
            </span>
          ))}
        </div>
        <span className="top__rule" aria-hidden="true" />
        <a className="btn btn--ink btn--sm" href="#indir">{t.nav.download}<Icon name="arrow" /></a>
      </div>
    </header>
  )
}

function StoreButton({ url, label, store, soon, icon, primary }: {
  url: string; label: string; store: string; soon: string; icon: 'menubar' | 'taskbar'; primary: boolean
}) {
  const cls = `btn ${primary ? 'btn--ink' : 'btn--line'}`
  const body = (
    <>
      <Icon name={icon} />
      <span className="btn__text">
        <span>{label}</span>
        <small>{url ? store : `${store} · ${soon}`}</small>
      </span>
    </>
  )
  return url ? (
    <a className={cls} href={url} target="_blank" rel="noopener noreferrer">{body}</a>
  ) : (
    <span className={`${cls} is-soon`} aria-disabled="true">{body}</span>
  )
}

export function Downloads({ t }: { t: Strings }) {
  const live = Boolean(links.macAppStore || links.microsoftStore)
  return (
    <div className="downloads">
      <div className="downloads__row">
        <StoreButton url={links.macAppStore} label={t.download.mac} store={t.download.macStore}
          soon={t.download.soon} icon="menubar" primary />
        <StoreButton url={links.microsoftStore} label={t.download.win} store={t.download.winStore}
          soon={t.download.soon} icon="taskbar" primary={false} />
      </div>
      {!live && <p className="downloads__note">{t.download.soonNote}</p>}
    </div>
  )
}

export function Hero({ t }: { t: Strings }) {
  return (
    <section className="hero" id="indir">
      <p className="eyebrow reveal" style={{ '--d': 0 } as CSSProperties}>{t.hero.eyebrow}</p>
      <h1 className="hero__title">
        <span className="reveal" style={{ '--d': 1 } as CSSProperties}>{t.hero.line1}</span>
        <span className="hero__accent reveal" style={{ '--d': 2 } as CSSProperties}>{t.hero.line2}</span>
      </h1>
      <p className="hero__sub reveal" style={{ '--d': 3 } as CSSProperties}>
        {t.hero.sub[0]}<br />{t.hero.sub[1]}
      </p>
      <div className="reveal" style={{ '--d': 4 } as CSSProperties}><Downloads t={t} /></div>
    </section>
  )
}

export function Steps({ t }: { t: Strings }) {
  const [a, b, c] = t.steps.items
  return (
    <section className="steps" id="nasil">
      <div className="steps__head">
        <div>
          <p className="eyebrow eyebrow--accent">{t.steps.eyebrow}</p>
          <h2 className="h2">{t.steps.title[0]}<br />{t.steps.title[1]}<span className="pixel-dot" aria-hidden="true" /></h2>
        </div>
        <p className="steps__side">{t.steps.side}</p>
      </div>
      <ol className="steps__list">
        <li className="step">
          <div className="step__art step__art--menu" aria-hidden="true">
            <div className="mini-bar"><Icon name="paw" /></div>
            <ul className="mini-menu">
              {[0, 1, 2].map((i) => <li key={i} className={i === 1 ? 'is-hl' : ''}>{i === 1 ? <><Icon name="check" />{t.demo.menu[1]}</> : <span className="skel" />}</li>)}
            </ul>
          </div>
          <StepText n="01" title={a.title} text={a.text} />
        </li>
        <li className="step__arrow" aria-hidden="true"><svg viewBox="0 0 80 24"><path d="M2 14c22-12 50-12 72 0m-8-8 8 8-10 4" /></svg></li>
        <li className="step">
          <div className="step__art step__art--sheet" aria-hidden="true">
            <img src="/sample-sheet.webp" alt="" width="384" height="256" loading="lazy" />
          </div>
          <StepText n="02" title={b.title} text={b.text} />
        </li>
        <li className="step__arrow" aria-hidden="true"><svg viewBox="0 0 80 24"><path d="M2 14c22-12 50-12 72 0m-8-8 8 8-10 4" /></svg></li>
        <li className="step">
          <div className="step__art step__art--desk" aria-hidden="true">
            <span className="lights"><i /><i /><i /></span>
            <span className="sparkle"><i /><i /><i /></span>
            <Sprite kind="pet" action="idle" scale={0.62} />
          </div>
          <StepText n="03" title={c.title} text={c.text} />
        </li>
      </ol>
    </section>
  )
}

function StepText({ n, title, text }: { n: string; title: string; text: string }) {
  return (
    <div className="step__text">
      <h3><span className="step__n">{n}</span>{title}</h3>
      <p>{text}</p>
    </div>
  )
}

export function Features({ t }: { t: Strings }) {
  return (
    <section className="features" id="ozellikler">
      <div className="features__top">
        <h2 className="h2 h2--xl">{t.features.title[0]}<br />{t.features.title[1]}</h2>
        <div className="features__nap" aria-hidden="true">
          <div className="features__bubble"><Bubble text="Zzz…" scale={1} /></div>
          <Sprite kind="pet" action="sleep" scale={1.3} />
        </div>
      </div>
      <ul className="features__list">
        {t.features.items.map((s) => <li key={s}>{s}</li>)}
      </ul>
      <ul className="privacy">
        {t.features.privacy.map((s) => <li key={s}><Icon name="check" />{s}</li>)}
      </ul>
    </section>
  )
}

export function Cta({ t }: { t: Strings }) {
  return (
    <section className="cta">
      <h2 className="cta__title">{t.cta.title}</h2>
      <Downloads t={t} />
    </section>
  )
}

export function Footer({ t }: { t: Strings }) {
  return (
    <footer className="foot">
      <div className="foot__walk" aria-hidden="true"><Sprite kind="pet" action="walk" scale={0.42} /></div>
      <div className="foot__row">
        <a className="brand" href="#top" aria-label="Miploo">
          <img src="/icon-256.png" alt="" width="32" height="32" />
          <span>Miploo</span>
        </a>
        <span className="foot__rule" aria-hidden="true" />
        <p className="foot__tag">{t.footer.tagline}</p>
        <nav className="foot__nav">
          <a href={links.support} target="_blank" rel="noopener noreferrer">{t.footer.support}</a>
          <a href={links.privacy} target="_blank" rel="noopener noreferrer">{t.footer.privacy}</a>
        </nav>
      </div>
      <p className="foot__note">© {YEAR} Miploo · {t.footer.note}</p>
    </footer>
  )
}
