import type { CSSProperties } from 'react'

/** The app's pixel speech bubble: paper body, ink outline, lilac drop shadow, a stepped tail. */
export function Bubble({ text, scale = 1 }: { text: string; scale?: number }) {
  return (
    <div className="bubble" style={{ '--bs': scale } as CSSProperties} role="status">
      <span>{text}</span>
    </div>
  )
}
