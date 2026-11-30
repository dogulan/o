import { TONES } from '../lib/format'

function Logo() {
  return (
    <svg viewBox="0 0 512 512" className="h-8 w-8 shrink-0" aria-hidden>
      <rect width="512" height="512" rx="112" fill="#0b111b" />
      <rect x="24" y="24" width="464" height="464" rx="96" fill="none" stroke="#10b981" strokeOpacity=".35" strokeWidth="8" />
      <circle cx="256" cy="230" r="118" fill="none" stroke="#e2e8f0" strokeWidth="20" />
      <path d="M256 160l44 32-17 52h-54l-17-52z" fill="#e2e8f0" />
      <path d="M170 384v-34M226 384v-58M282 384v-44M338 384v-72M138 384h236" stroke="#10b981" strokeWidth="22" strokeLinecap="round" />
    </svg>
  )
}

export default function Header({ status }) {
  const demo = status?.mode === 'demo'
  return (
    <header className="sticky top-0 z-30 border-b border-white/5 bg-ink-950/85 backdrop-blur-xl">
      <div className="mx-auto flex max-w-[1600px] items-center gap-3 px-4 py-3 lg:px-6">
        <Logo />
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
