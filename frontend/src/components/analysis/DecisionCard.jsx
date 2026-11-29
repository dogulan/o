import { odd, pct, relTime, riskTone, signed, TONES } from '../../lib/format'
import { IconCheck, IconPlus, IconRefresh } from '../Icons'
import ConfidenceGauge from './ConfidenceGauge'
import { SourceChip } from './shared'

export default function DecisionCard({ data, inCoupon, onToggleCoupon, onRefresh, refreshing }) {
  const a = data.analysis
  const p = data.picks.primary
  const edgeTone = a.value_edge_percent > 0 ? 'text-emerald-300' : 'text-rose-300'
  const accent = data.mode.key === 'balanced' ? 'from-emerald-500/15' : 'from-violet-500/20'
  return (
    <div className={`card overflow-hidden bg-gradient-to-br ${accent} via-ink-900/80 to-ink-900/80 p-4 sm:p-5`}>
      <div className="flex items-start gap-3 sm:items-center sm:gap-4">
        <div className="min-w-0 flex-1">
          <div className="label mb-1 flex items-center gap-2">
            Ana Tahmin · {data.mode.label}
          </div>
          <div className="text-[22px] font-extrabold leading-tight text-white sm:text-[28px]">{a.primary_pick}</div>
          <div className="mt-1 text-[13px] text-slate-400">{a.market}</div>

          <div className="mt-3 flex flex-wrap items-center gap-2">
            <span className="num rounded-lg bg-black/30 px-2.5 py-1 text-[18px] font-extrabold text-white ring-1 ring-white/10">
              {odd(a.odds)}
            </span>
            {p && <SourceChip source={p.odds_source} />}
            <span className={`chip ${TONES[riskTone(a.risk_level)]}`}>Risk: {a.risk_level}</span>
            <span className={`chip ${TONES.slate}`}>
              Value <span className={`num ${edgeTone}`}>{signed(a.value_edge_percent)}%</span>
            </span>
            {p && (
              <span className={`chip ${TONES.slate}`} title="Nihai (revize) olasılık">
                Olasılık <span className="num text-white">{pct(p.p_final)}</span>
              </span>
            )}
          </div>
        </div>
        <ConfidenceGauge value={a.confidence_score} />
      </div>

      <div className="mt-4 flex flex-wrap items-center gap-2">
        <button onClick={onToggleCoupon} className={inCoupon ? 'btn bg-sky-500/15 text-sky-200 ring-1 ring-sky-500/40 hover:bg-sky-500/25' : 'btn-primary'}>
          {inCoupon ? <IconCheck size={16} /> : <IconPlus size={16} />}
          {inCoupon ? 'Kuponda (çıkar)' : 'Kupona Ekle'}
        </button>
        <button onClick={onRefresh} disabled={refreshing} className="btn-ghost" title="Önbelleği atla ve yeniden analiz et">
          <IconRefresh size={15} className={refreshing ? 'animate-spin' : ''} />
          Yenile
        </button>
        <div className="ml-auto text-right text-[11px] leading-tight text-slate-500">
          <div>
            Motor: <span className="text-slate-300">{data.meta.ai_engine}</span>
            {data.meta.cached && <span className="ml-1 text-sky-300">· önbellek</span>}
          </div>
          <div>Oluşturuldu {relTime(data.meta.generated_at)}</div>
        </div>
      </div>
    </div>
  )
}
