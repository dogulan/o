import { useState } from 'react'
import { odd, pct, signed, TONES } from '../../lib/format'
import { IconCheck, IconPlus } from '../Icons'
import { Section, SourceChip } from './shared'

export default function AlternativesTab({ data, isIn, onAdd }) {
  const [onlyBand, setOnlyBand] = useState(false)
  const rows = data.markets.filter((m) => !onlyBand || m.in_band)
  const byLabel = Object.fromEntries(data.markets.map((m) => [m.label, m]))
  return (
    <div className="space-y-3">
      <div className="grid gap-3 sm:grid-cols-2">
        {data.analysis.alternatives.map((alt, i) => {
          const m = byLabel[alt.pick]
          const added = m && isIn(m.key)
          return (
            <div key={i} className="card p-4">
              <div className="label">Alternatif {i + 1}</div>
              <div className="mt-1 flex items-start gap-2">
                <div className="min-w-0 flex-1 text-[18px] font-extrabold text-white">{alt.pick}</div>
                <span className="num rounded-lg bg-black/30 px-2 py-0.5 text-[16px] font-bold text-white ring-1 ring-white/10">{odd(alt.odds)}</span>
              </div>
              <div className="mt-2 flex flex-wrap gap-1.5">
                <span className={`chip ${TONES.slate}`}>Güven <b className="num text-white">{alt.confidence_score.toFixed(1)}</b>/10</span>
                {m && <span className={`chip ${TONES.slate}`}>Olasılık <b className="num text-white">{pct(m.p)}</b></span>}
                {m && <SourceChip source={m.odds_source} />}
                {m && !m.in_band && <span className={`chip ${TONES.amber}`} title="Risk modu kriterlerine tam uymuyor">Mod bandı dışı</span>}
              </div>
              <p className="mt-2 text-[12.5px] leading-snug text-slate-400">{alt.short_reason}</p>
              {m && (
                <button onClick={() => onAdd(m, alt.confidence_score)} className={`mt-3 w-full ${added ? 'btn bg-sky-500/15 text-sky-200 ring-1 ring-sky-500/40' : 'btn-ghost'}`}>
                  {added ? <IconCheck size={15} /> : <IconPlus size={15} />}
                  {added ? 'Kuponda' : 'Bunu Kupona Ekle'}
                </button>
              )}
            </div>
          )
        })}
      </div>

      <Section
        title="Tüm Piyasalar"
        right={
          <label className="flex cursor-pointer items-center gap-1.5 text-[11px] text-slate-400">
            <input type="checkbox" checked={onlyBand} onChange={(e) => setOnlyBand(e.target.checked)} className="accent-emerald-500" />
            Sadece mod bandındakiler
          </label>
        }
      >
        <div className="-mx-4 overflow-x-auto px-4">
          <table className="w-full min-w-[560px] text-[12px]">
            <thead>
              <tr className="text-left text-[10px] uppercase tracking-wider text-slate-500">
                <th className="py-1.5 font-semibold">Tahmin</th>
                <th className="font-semibold">Model</th>
                <th className="font-semibold">Oran</th>
                <th className="font-semibold">Value</th>
                <th className="font-semibold">Destek</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {rows.map((m) => {
                const added = isIn(m.key)
                return (
                  <tr key={m.key} className={`border-t border-white/5 ${m.in_band ? '' : 'opacity-60'}`}>
                    <td className="py-2 pr-2">
                      <div className="font-semibold text-slate-200">{m.label}</div>
                      <div className="text-[10px] text-slate-500">{m.group}{m.in_band && <span className="ml-1 text-emerald-400">· mod bandında</span>}</div>
                    </td>
                    <td className="num text-slate-200">{pct(m.p)}</td>
                    <td className="pr-2">
                      <div className="flex items-center gap-1.5"><span className="num font-bold text-white">{odd(m.odds)}</span><SourceChip source={m.odds_source} /></div>
                    </td>
                    <td className={`num font-semibold ${m.edge > 0 ? 'text-emerald-300' : 'text-rose-300'}`}>{signed(m.edge * 100)}%</td>
                    <td className="num text-slate-400">{m.support.form_hits}/{m.support.form_n}</td>
                    <td className="text-right">
                      <button
                        onClick={() => onAdd(m)}
                        className={`rounded-lg p-1.5 ${added ? 'bg-sky-500/20 text-sky-200' : 'bg-white/5 text-slate-300 hover:bg-white/10'}`}
                        aria-label={added ? 'Kuponda' : 'Kupona ekle'}
                        title={added ? 'Kuponda' : 'Kupona ekle'}
                      >
                        {added ? <IconCheck size={14} /> : <IconPlus size={14} />}
                      </button>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      </Section>
    </div>
  )
}
