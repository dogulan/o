import { IconBolt, IconShield } from '../Icons'

const MODES = [
  { key: 'balanced', label: 'Dengeli & Mantıklı', short: 'Dengeli', hint: '1.45–1.85 · %62+', icon: IconShield },
  { key: 'high_odds', label: 'Yüksek Oran & Value', short: 'Yüksek Oran', hint: '2.30–4.50 · value > 1.05', icon: IconBolt },
]

export default function ModeToggle({ mode, onChange, disabled }) {
  return (
    <div role="radiogroup" aria-label="Risk modu" className="grid grid-cols-2 gap-1 rounded-2xl bg-white/[.03] p-1 ring-1 ring-white/5">
      {MODES.map((m) => {
        const on = mode === m.key
        const Icon = m.icon
        const tone = m.key === 'balanced' ? 'from-emerald-500/20 to-emerald-500/5 ring-emerald-500/40' : 'from-violet-500/25 to-fuchsia-500/5 ring-violet-500/40'
        return (
          <button
            key={m.key}
            role="radio"
            aria-checked={on}
            disabled={disabled}
            onClick={() => onChange(m.key)}
            className={`flex items-center gap-2.5 rounded-xl px-3 py-2 text-left transition ${
              on ? `bg-gradient-to-br ring-1 ${tone} text-white` : 'text-slate-400 hover:bg-white/5 hover:text-slate-200'
            }`}
          >
            <Icon size={18} className={on ? (m.key === 'balanced' ? 'text-emerald-300' : 'text-violet-300') : ''} />
            <span className="min-w-0">
              <span className="block truncate text-[13px] font-bold"><span className="sm:hidden">{m.short}</span><span className="hidden sm:inline">{m.label}</span></span>
              <span className="num block truncate text-[10px] text-slate-500">{m.hint}</span>
            </span>
          </button>
        )
      })}
    </div>
  )
}
