export type Totals = { views: number; visitors: number; clicks: number; mac: number; windows: number; clickers: number }
export type Day = { day: string; views: number; visitors: number; clicks: number }
export type Row = { name: string; visitors: number; events: number; clicks?: number }
export type Stats = {
  days: number; from: string; to: string
  totals: Totals; previous: Totals
  series: Day[]; countries: Row[]; referrers: Row[]; devices: Row[]; systems: Row[]; languages: Row[]
}

export class ApiError extends Error {
  status: number
  constructor(status: number) {
    super(`request failed: ${status}`)
    this.status = status
  }
}

async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(`/api/${path}`, { credentials: 'same-origin', ...init })
  if (!res.ok) throw new ApiError(res.status)
  return (await res.json()) as T
}

export const getStats = (days: number) => call<Stats>(`stats.php?days=${days}`)
export const signOut = () => call<{ ok: boolean }>('logout.php', { method: 'POST' })
export const signIn = (password: string) =>
  call<{ ok: boolean }>('login.php', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ password }) })
