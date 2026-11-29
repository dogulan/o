import { pct, TONES } from '../../lib/format'

export function Section({ title, icon, right, children, className = '' }) {
  return (
    <section className={`card p-4 ${className}`}>
      {(title || right) && (
        <div className="mb-3 flex items-center gap-2">
          {icon && <span className="text-slate-500">{icon}</span>}
          <h3 className="text-[13px] font-bold text-slate-200">{title}</h3>
          <div className="ml-auto">{right}</div>
        </div>
      )}
      {children}
    </section>
  )
}

export function Bar({ value, max = 1, tone = 'brand', marker }) {
  const w = Math.max(0, Math.min(100, (value / max) * 100))
  const color = { brand: 'bg-brand-500', sky: 'bg-sky-500', amber: 'bg-amber-500', rose: 'bg-rose-500', slate: 'bg-slate-500' }[tone]
  return (
    <div className="relative h-2 w-full overflow-hidden rounded-full bg-white/5">
      <div className={`h-full rounded-full ${color} transition-all duration-500`} style={{ width: `${w}%` }} />
      {marker != null && (
        <div className="absolute top-[-2px] h-3 w-0.5 rounded bg-white/70" style={{ left: `${Math.min(100, (marker / max) * 100)}%` }} title="Revizyon öncesi" />
      )}
    </div>
  )
}

export function SourceChip({ source }) {
  const map = {
    market: ['Piyasa', TONES.emerald, 'Bahis şirketleri ortalaması'],
    derived: ['Türetilmiş', TONES.sky, 'Piyasa oranlarından hesaplandı'],
    estimated: ['Tahmini', TONES.amber, 'Piyasada yok; model + marj ile tahmin edildi'],
  }
  const [label, tone, title] = map[source] || map.estimated
  return <span className={`chip ${tone}`} title={title}>{label}</span>
}

export function riskOf(p) {
  return p >= 0.62 ? 'Düşük' : p >= 0.42 ? 'Orta' : 'Yüksek'
}

export function ProbText({ p }) {
  return <span className="num">{pct(p)}</span>
}
