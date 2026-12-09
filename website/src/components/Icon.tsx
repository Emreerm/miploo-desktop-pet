type Name = 'heart' | 'walk' | 'moon' | 'paw' | 'check' | 'arrow' | 'menubar' | 'taskbar'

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
    case 'menubar':
      return <svg {...common}><rect x="3" y="4" width="18" height="15" rx="3" /><path d="M3 8.5h18" /><circle cx="17" cy="6.3" r=".6" fill="currentColor" /></svg>
    case 'taskbar':
      return <svg {...common}><rect x="3" y="4" width="18" height="15" rx="3" /><path d="M3 15h18" /><path d="M10 17h4" /></svg>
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
