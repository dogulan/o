import { TONES } from '../lib/format'

export default function Header({ status }) {
  const demo = status?.mode === 'demo'
  return (
    <header className="sticky top-0 z-30 border-b border-white/5 bg-ink-950/85 backdrop-blur-xl">
      <div className="mx-auto flex max-w-[1600px] items-center gap-3 px-4 py-3 lg:px-6">
        <img src="/icon.svg" alt="" className="h-8 w-8 rounded-lg" />
        <div className="min-w-0 flex-1">
          <h1 className="truncate text-[15px] font-extrabold tracking-tight text-white">Maç & Kupon Analiz</h1>
          <p className="truncate text-[11px] text-slate-500">Poisson + Yapay Zeka hibrit analiz · 10 Avrupa ligi</p>
        </div>
        {status && (
          <div className="flex items-center gap-1.5">
            <span className={`chip ${demo ? TONES.amber : TONES.emerald}`} title={status.demo_reason || 'Canlı veri'}>
              <span className={`h-1.5 w-1.5 rounded-full ${demo ? 'bg-amber-400' : 'bg-emerald-400 animate-pulse'}`} />
              {demo ? 'DEMO VERİ' : 'CANLI'}
            </span>
            {!demo && (
              <span className={`chip hidden sm:inline-flex ${TONES.slate}`} title="AI motoru">
                AI: {status.services.ai}
              </span>
            )}
          </div>
        )}
      </div>
    </header>
  )
}
