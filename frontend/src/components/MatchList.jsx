import { dateKey, dayTitle } from '../lib/format'
import MatchCard from './MatchCard'

export function MatchListSkeleton() {
  return (
    <div className="space-y-3">
      {Array.from({ length: 6 }).map((_, i) => (
        <div key={i} className="h-[104px] animate-pulse rounded-2xl border border-white/5 bg-ink-900/60" />
      ))}
    </div>
  )
}

export default function MatchList({ fixtures, tz, activeId, compact, onOpen, stickyTop = 'top-[57px]' }) {
  const today = dateKey(new Date(), tz)
  const groups = []
  for (const fx of fixtures) {
    const k = dateKey(fx.kickoff, tz)
    const last = groups[groups.length - 1]
    if (last && last.key === k) last.items.push(fx)
    else groups.push({ key: k, items: [fx] })
  }

  if (!fixtures.length) {
    return (
      <div className="card flex flex-col items-center gap-2 px-6 py-14 text-center">
        <span className="text-3xl">⚽</span>
        <p className="font-semibold text-slate-200">Bu filtrelere uygun maç bulunamadı</p>
        <p className="text-sm text-slate-500">Tarih aralığını genişletmeyi veya lig filtresini temizlemeyi deneyin.</p>
      </div>
    )
  }

  return (
    <div className="space-y-6">
      {groups.map((g) => {
        const t = dayTitle(g.key, today, tz)
        return (
          <section key={g.key}>
            <div className={`sticky ${stickyTop} z-10 -mx-1 mb-2 flex items-baseline gap-2 bg-ink-950/90 px-1 py-2 backdrop-blur`}>
              <h2 className="text-[15px] font-extrabold text-white">{t.label}</h2>
              <span className="text-[12px] text-slate-500">{t.sub}</span>
              <span className="num ml-auto text-[11px] text-slate-500">{g.items.length} maç</span>
            </div>
            <div className={`grid gap-2.5 ${compact ? '' : '2xl:grid-cols-2'}`}>
              {g.items.map((fx) => (
                <MatchCard key={fx.id} fx={fx} tz={tz} compact={compact} active={fx.id === activeId} onOpen={onOpen} />
              ))}
            </div>
          </section>
        )
      })}
    </div>
  )
}
