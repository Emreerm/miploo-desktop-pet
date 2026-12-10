import { Fragment, useEffect, useState, type CSSProperties } from 'react'
import type { Lang, Strings } from '../i18n'
import { links } from '../config'
import { Icon } from './Icon'
import { Sprite } from './Sprite'
import { track } from '../track'
import { Bubble } from './Bubble'

const YEAR = new Date().getFullYear()

export function Header({ t, lang, setLang }: { t: Strings; lang: Lang; setLang: (l: Lang) => void }) {
  // clear over the hero; the bar's colour arrives once the page has moved
  const [scrolled, setScrolled] = useState(false)
  useEffect(() => {
    const on = () => setScrolled(window.scrollY > 8)
    on()
    window.addEventListener('scroll', on, { passive: true })
    return () => window.removeEventListener('scroll', on)
  }, [])
  return (
    <header className={`top ${scrolled ? 'is-scrolled' : ''}`}>
      <a className="brand" href="#top" aria-label="Miploo">
        <img src="/icon-256.png" alt="" width="36" height="36" />
        <span>Miploo</span>
      </a>
      <nav className="top__nav">
        <a href="#nasil">{t.nav.how}</a>
        <a href="#ozellikler">{t.nav.features}</a>
        <a href="#platformlar">{t.platforms.eyebrow}</a>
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
        <a className="btn btn--gold btn--sm" href="#indir">{t.nav.download}<Icon name="arrow" /></a>
      </div>
    </header>
  )
}

function StoreButton({ url, label, store, soon, icon, primary }: {
  url: string; label: string; store: string; soon: string; icon: 'apple' | 'microsoft'; primary: boolean
}) {
  const target = icon === 'apple' ? 'mac' : 'windows'
  const cls = `btn ${primary ? 'btn--gold' : 'btn--line'}`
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
    <a className={cls} href={url} target="_blank" rel="noopener noreferrer" onClick={() => track({ type: 'click', target })}>{body}</a>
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
          soon={t.download.soon} icon="apple" primary />
        <StoreButton url={links.microsoftStore} label={t.download.win} store={t.download.winStore}
          soon={t.download.soon} icon="microsoft" primary={false} />
      </div>
      {!live && <p className="downloads__note">{t.download.soonNote}</p>}
    </div>
  )
}

export function Hero({ t }: { t: Strings }) {
  return (
    <section className="hero">
      <div className="stars" aria-hidden="true"><i /><i /><i /><i /><i /><i /></div>
      <p className="pill reveal" style={{ '--d': 0 } as CSSProperties}>
        <img src="/icon-256.png" alt="" width="30" height="30" />{t.hero.pill}
      </p>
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
      <div className="section-head">
        <div>
          <p className="eyebrow">{t.steps.eyebrow}</p>
          <h2 className="h2">{t.steps.title[0]}<br /><em>{t.steps.title[1]}</em></h2>
        </div>
        <p className="side">{t.steps.side}</p>
      </div>
      <ol className="steps__list">
        <li className="step step--menu">
          <StepText n="01" title={a.title} text={a.text} />
          <div className="step__stage" aria-hidden="true">
            <div className="mini-bar"><span /><span /><i><Icon name="paw" /></i></div>
            <ul className="mini-menu">
              {[0, 1, 2, 3].map((i) => <li key={i} className={i === 1 ? 'is-hl' : ''}>{i === 1 ? <><Icon name="check" />{t.demo.menu[1]}</> : <span className="skel" />}</li>)}
            </ul>
          </div>
        </li>
        <li className="step step--sheet">
          <StepText n="02" title={b.title} text={b.text} />
          <div className="step__stage" aria-hidden="true">
            <img src="/sample-sheet.webp" alt="" width="384" height="256" loading="lazy" />
          </div>
        </li>
        <li className="step step--desk">
          <StepText n="03" title={c.title} text={c.text} />
          <span className="step__sun" aria-hidden="true" />
          <div className="step__stage" aria-hidden="true">
            <span className="sparkle"><i /><i /><i /></span>
            <Sprite kind="pet" action="idle" scale={0.95} />
          </div>
        </li>
      </ol>
    </section>
  )
}

function StepText({ n, title, text }: { n: string; title: string; text: string }) {
  return (
    <div className="step__text">
      <span className="step__n">{n}</span>
      <h3>{title}</h3>
      <p>{text}</p>
    </div>
  )
}

export function Features({ t }: { t: Strings }) {
  const [touch, friends, clock, quiet] = t.features.cards
  return (
    <section className="features" id="ozellikler">
      <div className="section-head">
        <h2 className="h2">{t.features.title[0]}<br /><em>{t.features.title[1]}</em></h2>
        <p className="side">{t.features.side}</p>
      </div>
      <ul className="bento">
        <li className="tile tile--touch">
          <TileText {...touch} />
          <span className="tile__sun" aria-hidden="true" />
          <div className="tile__stage" aria-hidden="true">
            <span className="withbubble"><Bubble text={t.lines.petted[0]} scale={1.25} /><Sprite kind="pet" action="petted" scale={1.5} /></span>
          </div>
        </li>
        <li className="tile tile--friends">
          <TileText {...friends} />
          <div className="tile__stage" aria-hidden="true">
            <Sprite kind="cat" action="sit" scale={0.95} />
            <span className="withbubble"><Bubble text={t.lines.hi[3]} scale={1.15} /><Sprite kind="pet" action="idle" scale={0.95} flip /></span>
          </div>
        </li>
        <li className="tile tile--night">
          <TileText {...clock} />
          <div className="tile__stage" aria-hidden="true">
            <span className="withbubble"><Bubble text={t.lines.sleep[0]} scale={1.15} /><Sprite kind="pet" action="sleep" scale={1.15} /></span>
          </div>
        </li>
        <li className="tile tile--quiet">
          <TileText {...quiet} />
          <div className="tile__stage" aria-hidden="true">
            <Sprite kind="pet" action="sit" scale={1.15} />
          </div>
        </li>
        <li className="tile tile--cream">
          <h3>{t.features.quietTitle}</h3>
          <ul className="checks">
            {t.features.privacy.map((s) => <li key={s}><Icon name="check" />{s}</li>)}
          </ul>
        </li>
      </ul>
    </section>
  )
}

function TileText({ title, text }: { title: string; text: string }) {
  return (
    <div className="tile__text">
      <h3>{title}</h3>
      <p>{text}</p>
    </div>
  )
}

export function Platforms({ t }: { t: Strings }) {
  const p = t.platforms
  const head = (kind: 'mac' | 'win', name: string, live: boolean) => (
    <div className={`compare__col plat--${kind}`}>
      <div className="plat__shot" aria-hidden="true">
        {kind === 'mac' ? (
          <div className="menubar">
            <span className="menubar__left"><i /><i /><i /></span>
            <span className="paw"><Icon name="paw" /></span><span>09:41</span>
          </div>
        ) : (
          <div className="taskbar">
            <span className="taskbar__apps"><i /><i /><i /><i /></span>
            <span className="taskbar__tray"><span className="paw"><Icon name="paw" /></span><span>09:41</span></span>
          </div>
        )}
        <div className="plat__pet"><Sprite kind="pet" action="walk" scale={0.56} /></div>
      </div>
      <h3>{name}{!live && <small>{p.soon}</small>}</h3>
    </div>
  )
  return (
    <section className="platforms" id="platformlar">
      <div className="section-head">
        <div>
          <p className="eyebrow">{p.eyebrow}</p>
          <h2 className="h2">{p.title[0]}<br /><em>{p.title[1]}</em></h2>
        </div>
        <p className="side">{p.side}</p>
      </div>
      <div className="compare">
        <span className="compare__corner" aria-hidden="true" />
        {head('mac', 'Mac', Boolean(links.macAppStore))}
        {head('win', 'Windows', Boolean(links.microsoftStore))}
        {p.labels.map((label, i) => (
          <Fragment key={label}>
            <span className="compare__label">{label}</span>
            <span className="compare__val"><span className="sr-only">Mac: </span>{p.mac[i]}</span>
            <span className="compare__val"><span className="sr-only">Windows: </span>{p.win[i]}</span>
          </Fragment>
        ))}
      </div>
    </section>
  )
}

export function Cta({ t }: { t: Strings }) {
  return (
    <section className="cta" id="indir">
      <div className="cta__text">
        <img className="cta__icon" src="/icon-256.png" alt="" width="84" height="84" loading="lazy" />
        <p className="eyebrow">{t.cta.eyebrow}</p>
        <h2 className="h2">{t.cta.title[0]}<br /><em>{t.cta.title[1]}</em></h2>
        <p className="cta__sub">{t.cta.sub}</p>
        <Downloads t={t} />
        <ul className="cta__facts">
          {t.features.privacy.slice(0, 3).map((s) => <li key={s}><Icon name="check" />{s}</li>)}
        </ul>
        <p className="cta__needs">{t.cta.needs}</p>
      </div>
      <div className="cta__scene" aria-hidden="true">
        <span className="cta__sun" />
        <i className="cta__star" /><i className="cta__star" /><i className="cta__star" />
        <div className="cta__pets">
          <Sprite kind="cat" action="sit" scale={1.05} />
          <span className="withbubble"><Bubble text={t.lines.walk[2]} scale={1.05} /><Sprite kind="pet" action="sit" scale={1.5} flip /></span>
        </div>
      </div>
    </section>
  )
}

export function Footer({ t }: { t: Strings }) {
  const ext = { target: '_blank', rel: 'noopener noreferrer' }
  return (
    <footer className="foot">
      <div className="foot__walk" aria-hidden="true">
        <Sprite kind="pet" action="walk" scale={0.5} className="foot__dog" />
        <Sprite kind="cat" action="walk" scale={0.46} flip className="foot__cat" />
      </div>
      <div className="foot__grid">
        <div className="foot__brand">
          <a className="brand" href="#top" aria-label="Miploo">
            <img src="/icon-256.png" alt="" width="40" height="40" />
            <span>Miploo</span>
          </a>
          <p className="foot__tag">{t.footer.tagline}</p>
          <p className="foot__chips"><span>Mac</span><span>Windows</span></p>
        </div>
        <nav className="foot__col" aria-label={t.footer.site}>
          <h2>{t.footer.site}</h2>
          <a href="#nasil">{t.nav.how}</a>
          <a href="#ozellikler">{t.nav.features}</a>
          <a href="#platformlar">{t.platforms.eyebrow}</a>
          <a href="#indir">{t.nav.download}</a>
        </nav>
        <nav className="foot__col" aria-label={t.footer.help}>
          <h2>{t.footer.help}</h2>
          <a href={links.support} {...ext}>{t.footer.support}<Icon name="arrow" /></a>
          <a href={links.privacy} {...ext}>{t.footer.privacy}<Icon name="arrow" /></a>
          <a href={links.source} {...ext}>{t.footer.source}<Icon name="arrow" /></a>
        </nav>
      </div>
      <div className="foot__base">
        <span>© {YEAR} Miploo</span>
        <a href={links.sitePrivacy} target="_blank" rel="noopener noreferrer">{t.footer.counted}</a>
        <span>{t.footer.free}</span>
      </div>
    </footer>
  )
}
