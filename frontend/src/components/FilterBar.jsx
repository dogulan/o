import Flag from './Flag'
import { IconSearch, IconX } from './Icons'

const RANGES = [
  { key: 'today', label: 'Bugün' },
  { key: 'tomorrow', label: 'Yarın' },
  { key: 'week', label: 'Bu Hafta' },
]

export default function FilterBar({ leagues, selected, onToggleLeague, onClearLeagues, range, onRange, query, onQuery, counts }) {
  const all = selected.length === 0
  return (
    <div className="space-y-3">
      <div className="-mx-4 overflow-x-auto px-4 no-scrollbar lg:mx-0 lg:px-0">
        <div className="flex w-max gap-2 pb-1">
          <button
            onClick={onClearLeagues}
            className={`flex items-center gap-2 rounded-xl px-3 py-2 text-[13px] font-semibold ring-1 transition ${
              all ? 'bg-brand-500/15 text-brand-300 ring-brand-500/40' : 'bg-white/[.03] text-slate-400 ring-white/5 hover:text-slate-200'
            }`}
          >
            Tüm Ligler
            <span className="num rounded-md bg-black/30 px-1.5 text-[11px]">{counts.total}</span>
          </button>
          {leagues.map((lg) => {
            const on = selected.includes(lg.id)
            return (
              <button
                key={lg.id}
                onClick={() => onToggleLeague(lg.id)}
                aria-pressed={on}
                className={`flex items-center gap-2 rounded-xl px-3 py-2 text-[13px] font-semibold ring-1 transition ${
                  on ? 'bg-brand-500/15 text-white ring-brand-500/40' : 'bg-white/[.03] text-slate-400 ring-white/5 hover:text-slate-200'
                }`}
                title={`${lg.country} - ${lg.name}`}
              >
                <Flag code={lg.code} />
                <span className="whitespace-nowrap">{lg.name}</span>
                <span className="num rounded-md bg-black/30 px-1.5 text-[11px] text-slate-400">{counts[lg.id] || 0}</span>
              </button>
            )
          })}
        </div>
      </div>

      <div className="flex flex-col gap-2 sm:flex-row sm:items-center">
        <div className="flex rounded-xl bg-white/[.03] p-1 ring-1 ring-white/5">
          {RANGES.map((r) => (
            <button
              key={r.key}
              onClick={() => onRange(r.key)}
              className={`flex-1 rounded-lg px-4 py-1.5 text-[13px] font-semibold transition sm:flex-none ${
                range === r.key ? 'bg-ink-700 text-white shadow' : 'text-slate-400 hover:text-slate-200'
              }`}
            >
              {r.label}
            </button>
          ))}
        </div>
        <label className="relative flex-1">
          <IconSearch className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-slate-500" size={16} />
          <input
            value={query}
            onChange={(e) => onQuery(e.target.value)}
            placeholder="Takım veya lig ara…"
            className="w-full rounded-xl bg-white/[.03] py-2 pl-9 pr-9 text-sm text-white ring-1 ring-white/5 placeholder:text-slate-500 focus:outline-none focus:ring-brand-500/50"
          />
          {query && (
            <button onClick={() => onQuery('')} className="absolute right-2 top-1/2 -translate-y-1/2 rounded-md p-1 text-slate-500 hover:text-white" aria-label="Aramayı temizle">
              <IconX size={14} />
            </button>
          )}
        </label>
      </div>
    </div>
  )
}
