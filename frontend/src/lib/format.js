export const DEFAULT_TZ = 'Europe/Istanbul'

export function dateKey(date, tz = DEFAULT_TZ) {
  // en-CA -> YYYY-MM-DD
  return new Intl.DateTimeFormat('en-CA', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit' }).format(
    new Date(date)
  )
}

export function addDays(key, n) {
  const [y, m, d] = key.split('-').map(Number)
  const dt = new Date(Date.UTC(y, m - 1, d + n))
  return dt.toISOString().slice(0, 10)
}

export function timeText(iso, tz = DEFAULT_TZ) {
  return new Intl.DateTimeFormat('tr-TR', { timeZone: tz, hour: '2-digit', minute: '2-digit' }).format(new Date(iso))
}

export function dayTitle(key, todayKey, tz = DEFAULT_TZ) {
  const [y, m, d] = key.split('-').map(Number)
  const dt = new Date(Date.UTC(y, m - 1, d, 12))
  const long = new Intl.DateTimeFormat('tr-TR', { timeZone: 'UTC', day: 'numeric', month: 'long', weekday: 'long' }).format(dt)
  if (key === todayKey) return { label: 'Bugün', sub: long }
  if (key === addDays(todayKey, 1)) return { label: 'Yarın', sub: long }
  return { label: long.split(' ').slice(-1)[0], sub: long.split(' ').slice(0, 2).join(' ') }
}

export function dateTimeText(iso, tz = DEFAULT_TZ) {
  return new Intl.DateTimeFormat('tr-TR', {
    timeZone: tz, day: 'numeric', month: 'long', weekday: 'short', hour: '2-digit', minute: '2-digit',
  }).format(new Date(iso))
}

export function relTime(iso) {
  const diff = (Date.now() - new Date(iso).getTime()) / 60000
  if (diff < 1) return 'az önce'
  if (diff < 60) return `${Math.round(diff)} dk önce`
  return `${Math.round(diff / 60)} sa önce`
}

export const pct = (p, digits = 1) => (p == null ? '–' : `%${(p * 100).toFixed(digits)}`)
export const odd = (o) => (o == null ? '–' : Number(o).toFixed(2))
export const signed = (x, digits = 1) => `${x > 0 ? '+' : ''}${Number(x).toFixed(digits)}`

export function fold(s) {
  return (s || '')
    .replace(/İ/g, 'i')
    .replace(/I/g, 'ı')
    .toLowerCase()
    .replace(/ı/g, 'i')
    .normalize('NFKD')
    .replace(/[̀-ͯ]/g, '')
}

export function riskTone(level) {
  return level === 'Düşük' ? 'emerald' : level === 'Orta' ? 'amber' : 'rose'
}

export const TONES = {
  emerald: 'bg-emerald-500/10 text-emerald-300 ring-emerald-500/30',
  amber: 'bg-amber-500/10 text-amber-300 ring-amber-500/30',
  rose: 'bg-rose-500/10 text-rose-300 ring-rose-500/30',
  sky: 'bg-sky-500/10 text-sky-300 ring-sky-500/30',
  slate: 'bg-slate-500/10 text-slate-300 ring-slate-500/30',
  violet: 'bg-violet-500/10 text-violet-300 ring-violet-500/30',
}

export const RESULT_TR = { W: 'G', D: 'B', L: 'M' }
