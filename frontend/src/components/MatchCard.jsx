import { useCoupon } from '../context/CouponContext'
import { odd, timeText, TONES } from '../lib/format'
import Flag from './Flag'
import TeamBadge from './TeamBadge'

function OddBox({ label, value }) {
  return (
    <div className="flex min-w-[52px] flex-col items-center rounded-lg bg-black/25 px-2 py-1 ring-1 ring-white/5">
      <span className="text-[10px] font-semibold text-slate-500">{label}</span>
      <span className="num text-[13px] font-bold text-slate-100">{odd(value)}</span>
    </div>
  )
}

export default function MatchCard({ fx, tz, active, compact, onOpen }) {
  const { items } = useCoupon()
  const inCoupon = items.find((x) => x.fixtureId === fx.id)
  const st = fx.analysis_status || {}
  const analyzed = st.balanced || st.high_odds
  const live = fx.status === 'LIVE' || ['1H', '2H', 'HT', 'ET', 'P'].includes(fx.status)
  const finished = ['FT', 'AET', 'PEN'].includes(fx.status)
  const showScore = (live || finished) && fx.score?.home != null

  return (
    <button
      onClick={() => onOpen(fx.id)}
      className={`group w-full rounded-2xl border p-3 text-left transition sm:p-3.5 ${
        active
          ? 'border-brand-500/50 bg-brand-500/[.07]'
          : 'border-white/5 bg-ink-900/70 hover:border-white/10 hover:bg-ink-850'
      }`}
    >
      <div className="mb-2 flex items-center gap-2 text-[11px] text-slate-500">
        <Flag code={fx.league.code} className="h-3 w-[18px]" />
        <span className="truncate font-semibold text-slate-400">{fx.league.name}</span>
        <span className="hidden sm:inline">· {fx.round}</span>
        <span className="ml-auto flex items-center gap-1.5">
          {inCoupon && <span className={`chip ${TONES.sky}`}>Kuponda</span>}
          {analyzed ? (
            <span className={`chip ${TONES.emerald}`}>
              <span className="h-1.5 w-1.5 rounded-full bg-emerald-400" /> Analiz hazır
            </span>
          ) : (
            <span className={`chip ${TONES.slate}`}>Analiz edilmedi</span>
          )}
        </span>
      </div>

      <div className="flex items-center gap-3">
        <div className="w-12 shrink-0 text-center">
          {live ? (
            <span className="num text-[13px] font-bold text-rose-400">{fx.minute ? `${fx.minute}'` : 'CANLI'}</span>
          ) : finished ? (
            <span className="text-[11px] font-bold text-slate-500">MS</span>
          ) : (
            <span className="num text-[14px] font-bold text-white">{timeText(fx.kickoff, tz)}</span>
          )}
          {!live && !finished && fx.status_label !== 'Başlamadı' && (
            <span className="block text-[9px] text-slate-500">{fx.status_label}</span>
          )}
        </div>

        <div className="min-w-0 flex-1 space-y-1.5">
          {['home', 'away'].map((side) => (
            <div key={side} className="flex items-center gap-2">
              <TeamBadge team={fx[side]} size={22} />
              <span className="truncate text-[14px] font-semibold text-slate-100">{fx[side].name}</span>
              {showScore && <span className="num ml-auto text-[14px] font-bold text-white">{fx.score[side]}</span>}
            </div>
          ))}
        </div>

        {!compact && (
          <div className="hidden gap-1.5 sm:flex">
            <OddBox label="1" value={fx.preview_odds?.['1']} />
            <OddBox label="X" value={fx.preview_odds?.X} />
            <OddBox label="2" value={fx.preview_odds?.['2']} />
          </div>
        )}
      </div>

      {/* Mobil ve kompakt görünümde oranlar alt satırda */}
      <div className={`mt-2.5 flex gap-1.5 ${compact ? '' : 'sm:hidden'}`}>
        {['1', 'X', '2'].map((k) => (
          <div key={k} className="flex flex-1 items-center justify-between rounded-lg bg-black/25 px-2.5 py-1 ring-1 ring-white/5">
            <span className="text-[11px] font-semibold text-slate-500">{k}</span>
            <span className="num text-[13px] font-bold text-slate-100">{odd(fx.preview_odds?.[k])}</span>
          </div>
        ))}
      </div>
    </button>
  )
}
