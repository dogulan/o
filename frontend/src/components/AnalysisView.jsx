import { useCallback, useEffect, useRef, useState } from 'react'
import { useCoupon } from '../context/CouponContext'
import { api } from '../lib/api'
import { dateTimeText } from '../lib/format'
import AlternativesTab from './analysis/AlternativesTab'
import DecisionCard from './analysis/DecisionCard'
import ModeToggle from './analysis/ModeToggle'
import SquadTab from './analysis/SquadTab'
import StatsTab from './analysis/StatsTab'
import SummaryTab from './analysis/SummaryTab'
import { riskOf } from './analysis/shared'
import Flag from './Flag'
import { IconAlert, IconBack, IconChart, IconLayers, IconSpark, IconUsers } from './Icons'
import TeamBadge from './TeamBadge'

const TABS = [
  { key: 'summary', label: 'Analiz Özeti', icon: IconSpark },
  { key: 'stats', label: 'İstatistik & Poisson', icon: IconChart },
  { key: 'squad', label: 'Kadro & Gündem', icon: IconUsers },
  { key: 'alts', label: 'Alternatif Tercihler', icon: IconLayers },
]

function Loading({ mode }) {
  return (
    <div className="space-y-3">
      <div className="card flex items-center gap-3 p-5">
        <div className="h-9 w-9 animate-spin rounded-full border-2 border-brand-500/30 border-t-brand-400" />
        <div>
          <div className="text-[14px] font-bold text-white">Hibrit analiz hazırlanıyor…</div>
          <div className="text-[12px] text-slate-500">
            Poisson & form hesabı → {mode === 'balanced' ? 'Dengeli' : 'Value'} filtre → haber taraması & AI sentezi
          </div>
        </div>
      </div>
      {[180, 260].map((h) => <div key={h} className="animate-pulse rounded-2xl border border-white/5 bg-ink-900/60" style={{ height: h }} />)}
    </div>
  )
}

export default function AnalysisView({ matchId, fixture, tz, mode, onMode, onBack, onAnalyzed }) {
  const [store, setStore] = useState({})
  const [error, setError] = useState(null)
  const [loading, setLoading] = useState(false)
  const [tab, setTab] = useState('summary')
  const coupon = useCoupon()
  const ctrl = useRef(null)

  const key = `${matchId}:${mode}`
  const data = store[key]

  const load = useCallback(
    async (refresh = false) => {
      ctrl.current?.abort()
      const c = new AbortController()
      ctrl.current = c
      setLoading(true)
      setError(null)
      try {
        const res = await api.analysis(matchId, mode, refresh, { signal: c.signal })
        setStore((s) => ({ ...s, [`${matchId}:${mode}`]: res }))
        onAnalyzed?.(matchId, mode)
      } catch (e) {
        if (e.name !== 'AbortError') setError(e.message)
      } finally {
        if (ctrl.current === c) setLoading(false)
      }
    },
    [matchId, mode, onAnalyzed]
  )

  useEffect(() => {
    if (!store[key]) load()
    return () => ctrl.current?.abort()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  useEffect(() => setTab('summary'), [matchId])

  const fx = data?.match || fixture
  const inCoupon = (marketKey) => coupon.has(matchId, marketKey)

  const addMarket = (m, confidence = null) => {
    if (!fx) return
    if (coupon.has(matchId, m.key)) return coupon.remove(matchId)
    coupon.add({
      fixtureId: matchId,
      home: fx.home.name,
      away: fx.away.name,
      league: fx.league,
      kickoff: fx.kickoff,
      pick: m.label,
      marketKey: m.key,
      market: m.group || m.market,
      odds: m.odds,
      probability: m.p_final ?? m.p ?? m.p_model,
      confidence,
      riskLevel: riskOf(m.p_final ?? m.p ?? m.p_model),
      mode,
    })
  }

  const togglePrimary = () => {
    const p = data?.picks?.primary
    if (!p) return
    if (inCoupon(p.key)) return coupon.remove(matchId)
    coupon.add({
      fixtureId: matchId, home: fx.home.name, away: fx.away.name, league: fx.league, kickoff: fx.kickoff,
      pick: p.label, marketKey: p.key, market: data.analysis.market, odds: p.odds, probability: p.p_final,
      confidence: data.analysis.confidence_score, riskLevel: data.analysis.risk_level, mode,
    })
  }

  return (
    <div className="animate-fade-in space-y-3">
      {/* Maç başlığı */}
      <div className="card p-4">
        <div className="mb-3 flex items-center gap-2">
          <button onClick={onBack} className="btn-ghost -ml-1 px-2 py-1.5" aria-label="Maç listesine dön">
            <IconBack size={16} /> <span className="hidden sm:inline">Maçlar</span>
          </button>
          {fx && (
            <div className="ml-auto flex min-w-0 items-center gap-2 text-[12px] text-slate-400">
              <Flag code={fx.league.code} />
              <span className="truncate">{fx.league.country} · {fx.league.name}</span>
            </div>
          )}
        </div>
        {fx ? (
          <>
            <div className="grid grid-cols-[1fr_auto_1fr] items-center gap-3">
              <div className="flex min-w-0 flex-col items-center gap-1.5 text-center sm:flex-row sm:justify-end sm:text-right">
                <span className="order-2 truncate text-[15px] font-extrabold text-white sm:order-1 sm:text-[18px]">{fx.home.name}</span>
                <span className="order-1 sm:order-2"><TeamBadge team={fx.home} size={40} /></span>
              </div>
              <div className="text-center">
                {fx.score?.home != null ? (
                  <div className="num text-[24px] font-extrabold text-white">{fx.score.home} - {fx.score.away}</div>
                ) : (
                  <div className="num text-[13px] font-bold text-slate-500">VS</div>
                )}
                <div className="text-[10px] text-slate-500">{fx.status_label}</div>
              </div>
              <div className="flex min-w-0 flex-col items-center gap-1.5 text-center sm:flex-row sm:text-left">
                <TeamBadge team={fx.away} size={40} />
                <span className="truncate text-[15px] font-extrabold text-white sm:text-[18px]">{fx.away.name}</span>
              </div>
            </div>
            <div className="mt-2 text-center text-[12px] text-slate-500">
              {dateTimeText(fx.kickoff, tz)} {fx.venue && `· ${fx.venue}`} {fx.round && `· ${fx.round}`}
            </div>
          </>
        ) : (
          <div className="h-16 animate-pulse rounded-xl bg-white/5" />
        )}
      </div>

      <ModeToggle mode={mode} onChange={onMode} />

      {error && !data && (
        <div className="card flex flex-col items-center gap-3 p-6 text-center">
          <IconAlert className="text-rose-400" size={26} />
          <div className="font-semibold text-white">Analiz alınamadı</div>
          <div className="text-[13px] text-slate-400">{error}</div>
          <button onClick={() => load()} className="btn-primary">Tekrar dene</button>
        </div>
      )}

      {!data && !error && <Loading mode={mode} />}

      {data && (
        <>
          <DecisionCard
            data={data}
            inCoupon={inCoupon(data.picks.primary?.key)}
            onToggleCoupon={togglePrimary}
            onRefresh={() => load(true)}
            refreshing={loading}
          />

          <div className="sticky top-[57px] z-20 -mx-4 bg-ink-950/90 px-4 py-1.5 backdrop-blur lg:mx-0 lg:px-0">
            <div className="flex gap-1 overflow-x-auto rounded-2xl bg-white/[.03] p-1 ring-1 ring-white/5 no-scrollbar">
              {TABS.map((t) => {
                const Icon = t.icon
                const on = tab === t.key
                return (
                  <button
                    key={t.key}
                    onClick={() => setTab(t.key)}
                    className={`flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-xl px-3 py-2 text-[12.5px] font-semibold transition 2xl:flex-1 2xl:justify-center ${
                      on ? 'bg-ink-700 text-white shadow' : 'text-slate-400 hover:text-slate-200'
                    }`}
                  >
                    <Icon size={15} /> {t.label}
                  </button>
                )
              })}
            </div>
          </div>

          <div className={loading ? 'opacity-60 transition' : 'transition'}>
            {tab === 'summary' && <SummaryTab data={data} />}
            {tab === 'stats' && <StatsTab data={data} />}
            {tab === 'squad' && <SquadTab data={data} />}
            {tab === 'alts' && <AlternativesTab data={data} isIn={inCoupon} onAdd={addMarket} />}
          </div>

          <p className="px-1 pb-4 text-center text-[11px] leading-relaxed text-slate-600">
            Analizler istatistiksel model ve yapay zeka çıktısıdır; kesinlik içermez ve yatırım tavsiyesi değildir.
            Lütfen bütçenize uygun ve sorumlu şekilde oynayın (18+).
          </p>
        </>
      )}
    </div>
  )
}
