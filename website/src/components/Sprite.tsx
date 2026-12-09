import type { CSSProperties } from 'react'
import sprites from '../data/sprites.json'

export type PetAction = keyof typeof sprites.pet

type Props = {
  kind: 'pet' | 'cat'
  action?: PetAction
  /** Screen pixels per sprite pixel. */
  scale: number
  flip?: boolean
  /** Hold the first frame instead of playing (a standing cat, reduced motion). */
  still?: boolean
  className?: string
}

/** One action's frame strip, played with a CSS steps() animation. */
export function Sprite({ kind, action = 'idle', scale, flip = false, still = false, className = '' }: Props) {
  const meta = kind === 'cat' ? sprites.cat.walk : sprites.pet[action]
  const src = kind === 'cat' ? '/cat/walk.png' : `/pet/${action}.png`
  const w = Math.round(meta.w * scale)
  const h = Math.round(meta.h * scale)
  const style = {
    width: w,
    height: h,
    backgroundImage: `url(${src})`,
    backgroundSize: `${w * meta.frames}px ${h}px`,
    '--strip': `-${w * meta.frames}px`,
    '--frames': meta.frames,
    '--dur': `${meta.frames / meta.fps}s`,
    transform: flip ? 'scaleX(-1)' : undefined,
  } as CSSProperties
  return <div className={`sprite ${still ? 'sprite--still' : ''} ${className}`} style={style} aria-hidden="true" />
}
