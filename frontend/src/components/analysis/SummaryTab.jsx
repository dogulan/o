import { pct } from '../../lib/format'
import { IconAlert, IconInfo, IconSpark } from '../Icons'
import { Bar, Section } from './shared'

const QUICK = [
  ['1', 'MS 1'], ['X', 'MS X'], ['2', 'MS 2'], ['O1.5', '1.5 Üst'], ['O2.5', '2.5 Üst'], ['BTTS_Y', 'KG Var'],
]

export default function SummaryTab({ data }) {
  const a = data.analysis
  const probs = data.model.probabilities
  return (
    <div className="grid gap-3 lg:grid-cols-5">
      <Section title="Gerekçeler" icon={<IconSpark size={16} />} className="lg:col-span-3">
        <ul className="space-y-2.5">
          {a.reasoning_bullets.map((b, i) => (
            <li key={i} className="flex gap-2.5 text-[13.5px] leading-relaxed text-slate-300">
              <span className="num mt-0.5 flex h-5 w-5 shrink-0 items-center justify-center rounded-md bg-brand-500/15 text-[11px] font-bold text-brand-300">
                {i + 1}
              </span>
              <span>{b}</span>
            </li>
          ))}
        </ul>
      </Section>

      <div className="space-y-3 lg:col-span-2">
        <Section title="Risk Uyarıları" icon={<IconAlert size={16} />}>
          <ul className="space-y-2">
            {a.risk_warnings.map((w, i) => (
              <li key={i} className="flex gap-2 rounded-lg bg-amber-500/[.06] px-2.5 py-2 text-[12.5px] leading-snug text-amber-100/90 ring-1 ring-amber-500/15">
                <IconAlert size={14} className="mt-0.5 shrink-0 text-amber-400" />
                {w}
              </li>
            ))}
          </ul>
        </Section>

        <Section title="Model Olasılıkları" icon={<IconInfo size={16} />}>
          <div className="space-y-2">
            {QUICK.map(([k, label]) => (
              <div key={k} className="grid grid-cols-[64px_1fr_52px] items-center gap-2 text-[12px]">
                <span className="text-slate-400">{label}</span>
                <Bar value={probs[k]} />
                <span className="num text-right font-semibold text-slate-200">{pct(probs[k])}</span>
              </div>
            ))}
          </div>
        </Section>
      </div>

      {data.meta.warnings?.length > 0 && (
        <div className="rounded-xl bg-white/[.03] p-3 text-[12px] text-slate-400 ring-1 ring-white/5 lg:col-span-5">
          {data.meta.warnings.map((w, i) => <div key={i}>• {w}</div>)}
        </div>
      )}
    </div>
  )
}
