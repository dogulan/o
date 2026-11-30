import { useCallback, useEffect, useMemo, useState } from 'react'
import AnalysisView from './components/AnalysisView'
import { CouponAside, CouponDrawer } from './components/CouponPanel'
import FilterBar from './components/FilterBar'
import Header from './components/Header'
import { IconAlert } from './components/Icons'
import MatchList, { MatchListSkeleton } from './components/MatchList'
import { useHashRoute, useLocalState, useMediaQuery } from './hooks/useHashRoute'
import { api, STANDALONE } from './lib/api'
import { addDays, dateKey, DEFAULT_TZ, fold } from './lib/format'

export default function App() {
  const [status, setStatus] = useState(null)
  const [leagues, setLeagues] = useState([])
  const [fixtures, setFixtures] = useState(null)
  const [error, setError] = useState(null)
  const [selected, setSelected] = useLocalState('filter.leagues.v1', [])
  const [range, setRange] = useLocalState('filter.range.v1', 'week')
  const [mode, setMode] = useLocalState('analysis.mode.v1', 'balanced')
  const [query, setQuery] = useState('')
  const [debounced, setDebounced] = useState('')
  const { matchId, openMatch, goHome } = useHashRoute()
  const wide = useMediaQuery('(min-width: 1280px)')
  const tz = status?.timezone || DEFAULT_TZ

  const loadFixtures = useCallback(async () => {
    setError(null)
    try {
      const res = await api.fixtures()
      setFixtures(res.fixtures)
    } catch (e) {
      setError(e.message)
    }
  }, [])

  useEffect(() => {
    api.status().then(setStatus).catch(() => {})
    api.leagues().then(setLeagues).catch(() => {})
    loadFixtures()
  }, [loadFixtures])

  useEffect(() => {
    const t = setTimeout(() => setDebounced(query), 200)
    return () => clearTimeout(t)
  }, [query])

  useEffect(() => {
    if (matchId && !wide) window.scrollTo({ top: 0 })
  }, [matchId, wide])

  // Tarih + arama filtresi (lig sayaçları için lig filtresinden önce)
  const base = useMemo(() => {
    if (!fixtures) return []
    const today = dateKey(new Date(), tz)
    const tomorrow = addDays(today, 1)
    const q = fold(debounced.trim())
    return fixtures.filter((f) => {
      const k = dateKey(f.kickoff, tz)
      if (range === 'today' && k !== today) return false
      if (range === 'tomorrow' && k !== tomorrow) return false
      if (!q) return true
      return fold(f.home.name).includes(q) || fold(f.away.name).includes(q) || fold(f.league.name).includes(q)
    })
  }, [fixtures, range, debounced, tz])

  const counts = useMemo(() => {
    const c = { total: base.length }
    for (const f of base) c[f.league_id] = (c[f.league_id] || 0) + 1
    return c
  }, [base])

  const visible = useMemo(() => (selected.length ? base.filter((f) => selected.includes(f.league_id)) : base), [base, selected])

  const toggleLeague = (id) => setSelected((s) => (s.includes(id) ? s.filter((x) => x !== id) : [...s, id]))

  const onAnalyzed = useCallback((id, m) => {
    setFixtures((list) =>
      list?.map((f) => (f.id === id ? { ...f, analysis_status: { ...f.analysis_status, [m]: true } } : f))
    )
  }, [])

  const activeFixture = fixtures?.find((f) => f.id === matchId)
  const split = wide && matchId

  const list = (
    <div className="space-y-4">
      <FilterBar
        leagues={leagues}
        selected={selected}
        onToggleLeague={toggleLeague}
        onClearLeagues={() => setSelected([])}
        range={range}
        onRange={setRange}
        query={query}
        onQuery={setQuery}
        counts={counts}
      />
      {error ? (
        <div className="card flex flex-col items-center gap-3 p-8 text-center">
          <IconAlert className="text-rose-400" size={26} />
          <p className="font-semibold text-white">Maçlar yüklenemedi</p>
          <p className="text-[13px] text-slate-400">{error}{!STANDALONE && ' — Backend çalışıyor mu? (http://127.0.0.1:8000)'}</p>
          <button className="btn-primary" onClick={loadFixtures}>Tekrar dene</button>
        </div>
      ) : fixtures ? (
        <MatchList
          fixtures={visible}
          tz={tz}
          activeId={matchId}
          compact={split}
          onOpen={openMatch}
          stickyTop={split ? 'top-0' : 'top-[57px]'}
        />
      ) : (
        <MatchListSkeleton />
      )}
    </div>
  )

  return (
    <div className="min-h-[100dvh]">
      <Header status={status} />
      <div className="mx-auto flex max-w-[1600px]">
        <main className="min-w-0 flex-1 px-4 pb-28 pt-4 lg:px-6 lg:pb-10">
          {split ? (
            <div className="grid grid-cols-[380px_1fr] gap-5">
              <div className="no-scrollbar sticky top-[57px] h-[calc(100dvh-57px)] overflow-y-auto pb-6 pr-1">{list}</div>
              <AnalysisView
                matchId={matchId}
                fixture={activeFixture}
                tz={tz}
                mode={mode}
                onMode={setMode}
                onBack={goHome}
                onAnalyzed={onAnalyzed}
              />
            </div>
          ) : matchId ? (
            <AnalysisView
              matchId={matchId}
              fixture={activeFixture}
              tz={tz}
              mode={mode}
              onMode={setMode}
              onBack={goHome}
              onAnalyzed={onAnalyzed}
            />
          ) : (
            list
          )}
        </main>
        <CouponAside tz={tz} onOpenMatch={openMatch} />
      </div>
      <CouponDrawer tz={tz} onOpenMatch={openMatch} />
    </div>
  )
}
