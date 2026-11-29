import { useEffect, useState } from 'react'
import { useCoupon } from '../context/CouponContext'
import { odd, pct, riskTone, signed, timeText, TONES } from '../lib/format'
import Flag from './Flag'
import { IconChevronUp, IconTicket, IconTrash, IconX } from './Icons'

const STAKES = [50, 100, 250, 500]
const money = (x) => new Intl.NumberFormat('tr-TR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(x)

function RiskBar({ risk, level }) {
  const w = Math.round(risk * 100)
  const color = level === 'Düşük' ? 'bg-emerald-500' : level === 'Orta' ? 'bg-amber-500' : 'bg-rose-500'
  return (
    <div>
      <div className="mb-1 flex items-center justify-between text-[11px]">
        <span className="label">Kupon Risk Seviyesi</span>
        {level && <span className={`chip ${TONES[riskTone(level)]}`}>{level}</span>}
      </div>
      <div className="relative h-2.5 overflow-hidden rounded-full bg-gradient-to-r from-emerald-500/15 via-amber-500/15 to-rose-500/20">
        <div className={`h-full rounded-full ${color} transition-all duration-500`} style={{ width: `${w}%` }} />
      </div>
      <div className="mt-1 flex justify-between text-[10px] text-slate-500">
        <span>Kaybetme riski <b className="num text-slate-300">%{w}</b></span>
        <span>Tutma olasılığı <b className="num text-slate-300">{pct(1 - risk)}</b></span>
      </div>
    </div>
  )
}

export function CouponContent({ tz, onOpenMatch, onClose }) {
  const { items, remove, clear, stake, setStake, summary } = useCoupon()
  const [confirm, setConfirm] = useState(false)
  useEffect(() => {
    if (!confirm) return
    const t = setTimeout(() => setConfirm(false), 3000)
    return () => clearTimeout(t)
  }, [confirm])

  return (
    <div className="flex h-full flex-col">
      <div className="flex items-center gap-2 border-b border-white/5 px-4 py-3">
        <IconTicket size={18} className="text-brand-400" />
        <h2 className="text-[15px] font-extrabold text-white">Kupon Sepeti</h2>
        <span className="num rounded-md bg-white/5 px-1.5 text-[12px] text-slate-300">{items.length}</span>
        <div className="ml-auto flex items-center gap-1">
          {items.length > 0 && (
            <button
              onClick={() => (confirm ? (clear(), setConfirm(false)) : setConfirm(true))}
              className={`rounded-lg px-2 py-1 text-[11px] font-semibold transition ${confirm ? 'bg-rose-500/20 text-rose-200' : 'text-slate-400 hover:bg-white/5 hover:text-white'}`}
            >
              {confirm ? 'Emin misiniz?' : 'Temizle'}
            </button>
          )}
          {onClose && (
            <button onClick={onClose} className="rounded-lg p-1.5 text-slate-400 hover:bg-white/5 hover:text-white" aria-label="Kapat">
              <IconX size={16} />
            </button>
          )}
        </div>
      </div>

      <div className="flex-1 space-y-2 overflow-y-auto p-3">
        {items.length === 0 && (
          <div className="flex flex-col items-center gap-2 px-4 py-10 text-center">
            <div className="flex h-12 w-12 items-center justify-center rounded-2xl bg-white/5 text-slate-500"><IconTicket size={22} /></div>
            <p className="text-[13px] font-semibold text-slate-300">Kuponunuz boş</p>
            <p className="text-[12px] text-slate-500">Bir maça tıklayın, analizi inceleyin ve “Kupona Ekle” ile tahminleri burada toplayın.</p>
          </div>
        )}
        {items.map((x) => (
          <div key={x.fixtureId} className="group rounded-xl bg-white/[.03] p-2.5 ring-1 ring-white/5">
            <div className="flex items-center gap-1.5 text-[10px] text-slate-500">
              <Flag code={x.league.code} className="h-2.5 w-4" />
              <span className="truncate">{x.league.name}</span>
              <span className="num">· {timeText(x.kickoff, tz)}</span>
              <span className={`ml-auto chip ${x.mode === 'balanced' ? TONES.emerald : TONES.violet}`}>{x.mode === 'balanced' ? 'Dengeli' : 'Value'}</span>
              <button onClick={() => remove(x.fixtureId)} className="rounded-md p-1 text-slate-500 hover:bg-rose-500/15 hover:text-rose-300" aria-label="Kupondan sil">
                <IconTrash size={13} />
              </button>
            </div>
            <button onClick={() => onOpenMatch?.(x.fixtureId)} className="mt-1 block w-full truncate text-left text-[12.5px] font-semibold text-slate-200 hover:text-white">
              {x.home} – {x.away}
            </button>
            <div className="mt-1 flex items-center gap-2">
              <span className="min-w-0 flex-1 truncate text-[13px] font-bold text-brand-300">{x.pick}</span>
              {x.confidence != null && <span className="num text-[10px] text-slate-500">güven {x.confidence.toFixed(1)}</span>}
              <span className="num rounded-md bg-black/30 px-2 py-0.5 text-[13px] font-bold text-white">{odd(x.odds)}</span>
            </div>
          </div>
        ))}
      </div>

      {items.length > 0 && (
        <div className="space-y-3 border-t border-white/5 bg-ink-900/60 p-4 safe-bottom">
          <RiskBar risk={summary.risk} level={summary.level} />
          <div className="grid grid-cols-3 gap-2 text-center">
            <div className="rounded-lg bg-black/20 py-1.5">
              <div className="label">Toplam Oran</div>
              <div className="num text-[17px] font-extrabold text-white">{odd(summary.totalOdds)}</div>
            </div>
            <div className="rounded-lg bg-black/20 py-1.5">
              <div className="label">Ort. Güven</div>
              <div className="num text-[17px] font-extrabold text-white">{summary.avgConfidence ? summary.avgConfidence.toFixed(1) : '–'}</div>
            </div>
            <div className="rounded-lg bg-black/20 py-1.5" title="Model olasılığı × toplam oran − 1">
              <div className="label">Beklenen Değer</div>
              <div className={`num text-[17px] font-extrabold ${summary.expectedValue >= 0 ? 'text-emerald-300' : 'text-rose-300'}`}>
                {signed(summary.expectedValue * 100, 0)}%
              </div>
            </div>
          </div>
          <div>
            <label className="label mb-1 block" htmlFor="stake">Bahis Tutarı (₺)</label>
            <div className="flex gap-1.5">
              <input
                id="stake"
                type="number"
                min="0"
                step="10"
                inputMode="decimal"
                value={stake}
                onChange={(e) => setStake(e.target.value === '' ? '' : Math.max(0, Number(e.target.value)))}
                className="num w-full min-w-0 rounded-lg bg-black/30 px-3 py-2 text-[14px] font-bold text-white ring-1 ring-white/10 focus:outline-none focus:ring-brand-500/50"
              />
              {STAKES.map((s) => (
                <button key={s} onClick={() => setStake(s)} className={`num rounded-lg px-2 text-[11px] font-semibold ${Number(stake) === s ? 'bg-brand-500/20 text-brand-200' : 'bg-white/5 text-slate-400 hover:text-white'}`}>
                  {s}
                </button>
              ))}
            </div>
          </div>
          <div className="flex items-end justify-between rounded-xl bg-gradient-to-r from-brand-500/15 to-transparent px-3 py-2.5 ring-1 ring-brand-500/25">
            <div>
              <div className="label text-brand-300/80">Olası Kazanç</div>
              <div className="text-[10px] text-slate-500">Net kâr: <span className="num text-slate-300">₺{money(summary.profit)}</span></div>
            </div>
            <div className="num text-[22px] font-extrabold text-white">₺{money(summary.payout)}</div>
          </div>
        </div>
      )}
    </div>
  )
}

export function CouponAside({ tz, onOpenMatch }) {
  return (
    <aside className="sticky top-[57px] hidden h-[calc(100dvh-57px)] w-[340px] shrink-0 border-l border-white/5 bg-ink-950/60 lg:block xl:w-[360px]">
      <CouponContent tz={tz} onOpenMatch={onOpenMatch} />
    </aside>
  )
}

export function CouponDrawer({ tz, onOpenMatch }) {
  const { items, summary } = useCoupon()
  const [open, setOpen] = useState(false)
  useEffect(() => {
    document.body.style.overflow = open ? 'hidden' : ''
    return () => { document.body.style.overflow = '' }
  }, [open])

  return (
    <div className="lg:hidden">
      <button
        onClick={() => setOpen(true)}
        className="fixed inset-x-3 bottom-3 z-40 flex items-center gap-3 rounded-2xl bg-ink-800/95 px-4 py-3 shadow-2xl ring-1 ring-white/10 backdrop-blur safe-bottom"
        style={{ marginBottom: 'env(safe-area-inset-bottom)' }}
      >
        <span className="relative">
          <IconTicket size={20} className="text-brand-400" />
          {items.length > 0 && (
            <span className="num absolute -right-2 -top-2 flex h-4 min-w-4 items-center justify-center rounded-full bg-brand-500 px-1 text-[10px] font-bold text-ink-950">{items.length}</span>
          )}
        </span>
        <span className="text-[14px] font-bold text-white">Kupon</span>
        {items.length > 0 ? (
          <span className="ml-auto flex items-center gap-3 text-[12px] text-slate-400">
            Oran <b className="num text-[15px] text-white">{odd(summary.totalOdds)}</b>
            <IconChevronUp size={16} />
          </span>
        ) : (
          <span className="ml-auto text-[12px] text-slate-500">Boş</span>
        )}
      </button>

      {open && (
        <div className="fixed inset-0 z-50">
          <div className="absolute inset-0 animate-fade-in bg-black/60" onClick={() => setOpen(false)} />
          <div className="absolute inset-x-0 bottom-0 flex h-[85dvh] animate-slide-up flex-col overflow-hidden rounded-t-3xl border-t border-white/10 bg-ink-900">
            <div className="mx-auto mt-2 h-1 w-10 rounded-full bg-white/15" />
            <CouponContent tz={tz} onClose={() => setOpen(false)} onOpenMatch={(id) => { setOpen(false); onOpenMatch(id) }} />
          </div>
        </div>
      )}
    </div>
  )
}
