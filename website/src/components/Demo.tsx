import { useCallback, useEffect, useRef, useState } from 'react'
import { pick, type Strings } from '../i18n'
import { Sprite, type PetAction } from './Sprite'
import { Bubble } from './Bubble'
import { Icon } from './Icon'

type Platform = 'mac' | 'win'
type Actor = { x: number; facing: 1 | -1; action: PetAction; dur: number }
type Say = { who: 'pet' | 'cat'; text: string; key: number } | null

const PET_SPEED = 14 // percent of the stage width per second
const CAT_SPEED = 10

function useReducedMotion() {
  const [reduced, setReduced] = useState(() => matchMedia('(prefers-reduced-motion: reduce)').matches)
  useEffect(() => {
    const m = matchMedia('(prefers-reduced-motion: reduce)')
    const on = () => setReduced(m.matches)
    m.addEventListener('change', on)
    return () => m.removeEventListener('change', on)
  }, [])
  return reduced
}

function useClock() {
  const fmt = () => new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
  const [now, setNow] = useState(fmt)
  useEffect(() => {
    const id = setInterval(() => setNow(fmt()), 20_000)
    return () => clearInterval(id)
  }, [])
  return now
}

export function Demo({ t }: { t: Strings }) {
  const reduced = useReducedMotion()
  const clock = useClock()
  const [platform, setPlatform] = useState<Platform>('mac')
  const [pet, setPet] = useState<Actor>({ x: 60, facing: -1, action: 'fall', dur: 0 })
  const [cat, setCat] = useState<Actor>({ x: 24, facing: 1, action: 'idle', dur: 0 })
  const [say, setSay] = useState<Say>(null)
  const [landed, setLanded] = useState(false)
  const [dropping, setDropping] = useState(false)
  const [menuOpen, setMenuOpen] = useState(false)
  const [copied, setCopied] = useState(false)
  const [width, setWidth] = useState(900)
  const stage = useRef<HTMLDivElement>(null)
  const timers = useRef<number[]>([])
  const busyUntil = useRef(0)
  const sayKey = useRef(0)

  const later = useCallback((ms: number, fn: () => void) => {
    timers.current.push(window.setTimeout(fn, ms))
  }, [])
  const clearAll = useCallback(() => {
    timers.current.forEach(clearTimeout)
    timers.current = []
  }, [])
  useEffect(() => clearAll, [clearAll])

  const speak = useCallback((who: 'pet' | 'cat', text: string, ms = 2600) => {
    const key = ++sayKey.current
    setSay({ who, text, key })
    later(ms, () => setSay((s) => (s?.key === key ? null : s)))
  }, [later])

  // the latest actors, readable outside render (timers, handlers)
  const petRef = useRef(pet)
  const catRef = useRef(cat)
  const update = useCallback((who: 'pet' | 'cat', fn: (a: Actor) => Actor) => {
    const ref = who === 'pet' ? petRef : catRef
    ref.current = fn(ref.current)
    ;(who === 'pet' ? setPet : setCat)(ref.current)
  }, [])

  /** Walks an actor to x (percent), then lets it stand; returns the walk time in ms. */
  const walk = useCallback((who: 'pet' | 'cat', x: number, then: PetAction = 'idle') => {
    const a = who === 'pet' ? petRef.current : catRef.current
    const dx = x - a.x
    const ms = reduced ? 0 : (Math.abs(dx) / (who === 'pet' ? PET_SPEED : CAT_SPEED)) * 1000
    update(who, (b) => ({ x, facing: dx === 0 ? b.facing : dx > 0 ? 1 : -1, action: ms ? 'walk' : then, dur: ms }))
    if (ms) later(ms, () => update(who, (b) => ({ ...b, action: then, dur: 0 })))
    return ms
  }, [later, reduced, update])

  // measure the stage: sprites scale with it
  useEffect(() => {
    const el = stage.current
    if (!el) return
    const ro = new ResizeObserver(([e]) => setWidth(e.contentRect.width))
    ro.observe(el)
    return () => ro.disconnect()
  }, [])

  // the pet drops in the first time the demo comes into view
  useEffect(() => {
    const el = stage.current
    if (!el || landed) return
    const io = new IntersectionObserver(([e]) => {
      if (!e.isIntersecting) return
      io.disconnect()
      setDropping(true)
      later(reduced ? 0 : 650, () => {
        setLanded(true)
        update('pet', (a) => ({ ...a, action: 'idle' }))
        speak('pet', pick(t.lines.landed))
      })
    }, { threshold: 0.45 })
    io.observe(el)
    return () => io.disconnect()
  }, [landed, later, reduced, speak, t, update])

  // a little life of their own while nobody is playing
  useEffect(() => {
    if (reduced || !landed) return
    const id = setInterval(() => {
      if (Date.now() < busyUntil.current) return
      if (Math.random() < 0.6) {
        if (petRef.current.action !== 'sleep') walk('pet', 42 + Math.random() * 38)
      } else {
        walk('cat', 8 + Math.random() * 26)
      }
    }, 4200)
    return () => clearInterval(id)
  }, [landed, reduced, walk])

  const act = (kind: 'hi' | 'pet' | 'walk' | 'sleep') => {
    clearAll()
    setSay(null)
    // a walk cut short by clearAll would never get its end: stand both up
    update('pet', (p) => (p.action === 'walk' ? { ...p, action: 'idle' } : p))
    update('cat', (c) => (c.action === 'walk' ? { ...c, action: 'idle' } : c))
    busyUntil.current = Date.now() + 7000
    setLanded(true)
    if (kind === 'hi') {
      const i = Math.floor(Math.random() * t.lines.hi.length)
      const a = walk('cat', 30)
      const b = walk('pet', 54)
      later(Math.max(a, b) + 150, () => {
        update('pet', (p) => ({ ...p, facing: -1 }))
        update('cat', (c) => ({ ...c, facing: 1 }))
        speak('pet', t.lines.hi[i], 1700)
        later(1700, () => speak('cat', t.lines.reply[i], 2200))
      })
    } else if (kind === 'pet') {
      update('pet', (p) => ({ ...p, x: p.x, action: 'petted', dur: 0 }))
      speak('pet', pick(t.lines.petted))
      later(2800, () => update('pet', (p) => ({ ...p, action: 'idle' })))
    } else if (kind === 'walk') {
      const ms = walk('pet', petRef.current.x > 55 ? 40 : 82)
      speak('pet', pick(t.lines.walk), Math.max(2200, ms))
    } else {
      update('pet', (p) => ({ ...p, action: 'sleep', dur: 0 }))
      speak('pet', pick(t.lines.sleep), 3200)
      busyUntil.current = Date.now() + 12000
    }
  }

  const scale = Math.max(0.42, Math.min(1.15, width / 820))
  const catScale = scale * 0.36
  const bubbleScale = Math.max(0.7, Math.min(1, width / 760))

  return (
    <section className="demo" aria-labelledby="demo-title">
      <div className={`window window--${platform}`}>
        <div className="window__bar">
          {platform === 'mac' ? (
            <span className="lights" aria-hidden="true"><i /><i /><i /></span>
          ) : (
            <span className="lights lights--spacer" aria-hidden="true" />
          )}
          <h2 id="demo-title" className="window__title">{t.demo.title}</h2>
          <div className="seg" role="tablist" aria-label={t.demo.platformLabel}>
            {(['mac', 'win'] as const).map((p) => (
              <button key={p} role="tab" aria-selected={platform === p}
                className={platform === p ? 'is-on' : ''}
                onClick={() => { setPlatform(p); setMenuOpen(false) }}>
                {p === 'mac' ? 'macOS' : 'Windows'}
              </button>
            ))}
          </div>
          {platform === 'win' && (
            <span className="winctl" aria-hidden="true"><i>–</i><i>▢</i><i>✕</i></span>
          )}
        </div>

        <div className="scene" ref={stage} role="img" aria-label={t.demo.sceneLabel}>
          <svg className="hills" viewBox="0 0 900 300" preserveAspectRatio="none" aria-hidden="true">
            <path d="M0 170 C 120 120, 230 120, 330 150 S 560 210, 700 150 S 860 120, 900 140 L900 300 L0 300Z" fill="#E4D6F4" />
            <path d="M0 220 C 160 180, 300 200, 420 215 S 700 240, 900 205 L900 300 L0 300Z" fill="#D7C5EE" />
          </svg>
          <div className="faux-app" aria-hidden="true"><span /><span /><span /><i /><i /><i /><i /></div>
          <div className="grass" aria-hidden="true" />

          {platform === 'mac' && (
            <div className="menubar">
              <span className="menubar__left" aria-hidden="true"><i /><i /><i /></span>
              <PawButton open={menuOpen} copied={copied} onClick={() => setMenuOpen((o) => !o)} />
              <span className="menubar__clock">{clock}</span>
            </div>
          )}
          {platform === 'win' && (
            <div className="taskbar">
              <span className="taskbar__apps" aria-hidden="true"><i /><i /><i /><i /></span>
              <span className="taskbar__tray">
                <PawButton open={menuOpen} copied={copied} onClick={() => setMenuOpen((o) => !o)} />
                <span className="taskbar__clock">{clock}</span>
              </span>
            </div>
          )}
          {menuOpen && (
            <ul className={`appmenu appmenu--${platform}`} role="menu">
              {t.demo.menu.map((item, i) => (
                <li key={item} role="menuitem" tabIndex={-1}
                  className={i === 1 ? 'is-hl' : ''}
                  onClick={() => {
                    setMenuOpen(false)
                    if (i === 1) { setCopied(true); later(1600, () => setCopied(false)) }
                  }}>
                  {item}
                </li>
              ))}
            </ul>
          )}

          <div className={`ground ground--${platform}`}>
            <div className="actor" style={{ left: `${cat.x}%`, transitionDuration: `${cat.dur}ms` }}>
              {say?.who === 'cat' && <Bubble key={say.key} text={say.text} scale={bubbleScale} />}
              <Sprite kind="cat" scale={catScale} flip={cat.facing < 0} still={reduced || cat.action !== 'walk'} />
            </div>
            <div className={`actor ${!landed && !dropping ? 'actor--hidden' : ''} ${dropping && !landed ? 'actor--drop' : ''}`}
              style={{ left: `${pet.x}%`, transitionDuration: `${pet.dur}ms` }}>
              {say?.who === 'pet' && <Bubble key={say.key} text={say.text} scale={bubbleScale} />}
              <Sprite kind="pet" action={pet.action} scale={scale} flip={pet.facing < 0} still={reduced} />
            </div>
          </div>
        </div>
      </div>

      <div className="controls">
        <button onClick={() => act('hi')}>{t.demo.hi}</button>
        <button onClick={() => act('pet')}><Icon name="heart" />{t.demo.pet}</button>
        <span className="dot" aria-hidden="true" />
        <button onClick={() => act('walk')}><Icon name="walk" />{t.demo.walk}</button>
        <span className="dot" aria-hidden="true" />
        <button onClick={() => act('sleep')}><Icon name="moon" />{t.demo.sleep}</button>
      </div>
      {copied && <p className="sr-only" role="status">{t.steps.copied}</p>}
    </section>
  )
}

function PawButton({ open, copied, onClick }: { open: boolean; copied: boolean; onClick: () => void }) {
  return (
    <button className={`paw ${open ? 'is-open' : ''}`} onClick={onClick} aria-haspopup="menu" aria-expanded={open}
      aria-label="Miploo">
      <Icon name={copied ? 'check' : 'paw'} />
    </button>
  )
}
