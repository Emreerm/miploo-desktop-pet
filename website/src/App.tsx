import { useEffect, useState } from 'react'
import { initialLang, strings, type Lang } from './i18n'
import { Demo } from './components/Demo'
import { Cta, Features, Footer, Header, Hero, Platforms, Steps } from './components/Sections'
import { track } from './track'

let counted = false // one page view per load, even when React runs effects twice in development

export default function App() {
  const [lang, setLangState] = useState<Lang>(initialLang)
  const t = strings[lang]

  const setLang = (l: Lang) => {
    setLangState(l)
    try { localStorage.setItem('miploo-lang', l) } catch { /* private mode: keep it for this visit */ }
  }

  useEffect(() => {
    document.documentElement.lang = lang
    document.title = t.metaTitle
    document.querySelector('meta[name="description"]')?.setAttribute('content', t.metaDescription)
  }, [lang, t])

  useEffect(() => {
    if (counted) return
    counted = true
    track({ type: 'view' })
  }, [])

  return (
    <>
      <Header t={t} lang={lang} setLang={setLang} />
      <div className="page" id="top">
        <main>
          <Hero t={t} />
          <Demo t={t} />
          <Steps t={t} />
          <Features t={t} />
          <Platforms t={t} />
          <Cta t={t} />
        </main>
      </div>
      <Footer t={t} />
    </>
  )
}
