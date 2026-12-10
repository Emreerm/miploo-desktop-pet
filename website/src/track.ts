/**
 * Anonymous counting for the owner's statistics page: one page view per visit and clicks on the store buttons.
 * No cookie, no identifier kept in the browser. The server stores no IP address (see public/api/hit.php).
 */
type Hit = { type: 'view' } | { type: 'click'; target: 'mac' | 'windows' }

export function track(hit: Hit): void {
  try {
    const lang = document.documentElement.lang === 'tr' ? 'tr' : 'en'
    const body = JSON.stringify({ ...hit, lang, ref: document.referrer })
    if (!navigator.sendBeacon?.('/api/hit.php', body)) {
      void fetch('/api/hit.php', { method: 'POST', body, keepalive: true }).catch(() => undefined)
    }
  } catch {
    // Statistics must never break the page.
  }
}
