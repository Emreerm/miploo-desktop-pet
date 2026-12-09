type Name = 'heart' | 'walk' | 'moon' | 'paw' | 'check' | 'arrow' | 'apple' | 'microsoft'

/** Small line icons, drawn here so the page loads no icon font. */
export function Icon({ name }: { name: Name }) {
  const common = { width: 20, height: 20, viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor',
    strokeWidth: 1.8, strokeLinecap: 'round' as const, strokeLinejoin: 'round' as const, 'aria-hidden': true }
  switch (name) {
    case 'heart':
      return <svg {...common}><path d="M12 20s-7-4.4-7-10a4 4 0 0 1 7-2.6A4 4 0 0 1 19 10c0 5.6-7 10-7 10Z" /></svg>
    case 'walk':
      return <svg {...common}><circle cx="13.5" cy="4.5" r="1.8" /><path d="m9 21 2.5-6 2.5 2.5V21M7 12l3-4 4 1 2.5 3.5M11.5 15 10 8" /></svg>
    case 'moon':
      return <svg {...common}><path d="M20 14.5A8 8 0 1 1 9.5 4a6.5 6.5 0 0 0 10.5 10.5Z" /></svg>
    case 'check':
      return <svg {...common} strokeWidth={2.6}><path d="m5 12.5 4.5 4.5L19 7.5" /></svg>
    case 'arrow':
      return <svg {...common}><path d="M7 17 17 7M9 7h8v8" /></svg>
    case 'apple':
      // Apple's logo, for the Mac App Store button
      return (
        <svg width="24" height="24" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
          <path d="M12.152 6.896c-.948 0-2.415-1.078-3.96-1.04-2.04.027-3.91 1.183-4.961 3.014-2.117 3.675-.546 9.103 1.519 12.09 1.013 1.454 2.208 3.09 3.792 3.039 1.52-.065 2.09-.987 3.935-.987 1.831 0 2.35.987 3.96.948 1.637-.026 2.676-1.48 3.676-2.948 1.156-1.688 1.636-3.325 1.662-3.415-.039-.013-3.182-1.221-3.22-4.857-.026-3.04 2.48-4.494 2.597-4.559-1.429-2.09-3.623-2.324-4.39-2.376-2-.156-3.675 1.09-4.61 1.09zM15.53 3.83c.843-1.012 1.4-2.427 1.245-3.83-1.207.052-2.662.805-3.532 1.818-.78.896-1.454 2.338-1.273 3.714 1.338.104 2.715-.688 3.559-1.701" />
        </svg>
      )
    case 'microsoft':
      // Microsoft's four squares, for the Microsoft Store button
      return (
        <svg width="22" height="22" viewBox="0 0 23 23" aria-hidden="true">
          <path fill="#f25022" d="M0 0h11v11H0z" /><path fill="#7fba00" d="M12 0h11v11H12z" />
          <path fill="#00a4ef" d="M0 12h11v11H0z" /><path fill="#ffb900" d="M12 12h11v11H12z" />
        </svg>
      )
    case 'paw':
      // the tray paw's pads, from PawIcon.cs
      return (
        <svg width="18" height="18" viewBox="0 0 32 32" aria-hidden="true" fill="currentColor">
          <ellipse cx="16" cy="21.5" rx="7.5" ry="6.5" /><ellipse cx="6.5" cy="13" rx="3" ry="3.6" />
          <ellipse cx="12.2" cy="7.5" rx="3.1" ry="3.8" /><ellipse cx="19.8" cy="7.5" rx="3.1" ry="3.8" />
          <ellipse cx="25.5" cy="13" rx="3" ry="3.6" />
        </svg>
      )
  }
}
