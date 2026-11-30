// Backend'siz (tek dosya HTML) demo: /api uç noktalarının tarayıcı içi karşılığı.
// Analiz akışı backend/app/services/analyzer.py + synthesis.py ile aynıdır.
import { MODES, absenceMultipliers, round, runModel, select } from './engine'
import { MAIN_KEYS, altEntry, formatAbsence, marketName, marketRows, pickMeta, reasoning, riskWarnings } from './synthesis'
import { LEAGUES, LEAGUES_BY_ID, absencesAndNews, addDays, applyStatus, fixtureOdds, leagueFixtures, statsBundle, todayKey } from './mock'


const memo = new Map()
const cached = (key, fn) => {
  if (!memo.has(key)) memo.set(key, fn())
  return memo.get(key)
}
const analyzed = new Set()
const wait = (ms) => new Promise((r) => setTimeout(r, ms))

const fixturesOf = (lg) => cached(`fx:${lg.id}:${todayKey()}`, () => leagueFixtures(lg, todayKey(), 7))
const oddsOf = (lg) =>
  cached(`odds:${lg.id}:${todayKey()}`, () => Object.fromEntries(fixturesOf(lg).map((f) => [f.id, fixtureOdds(lg, f, todayKey())])))

// ---- Uç noktalar -----------------------------------------------------------
export async function status() {
  return {
    mode: 'demo',
    demo_reason: 'Tarayıcı içi demo — sunucu gerekmez',
    services: { football: 'demo', odds: 'demo', ai: 'demo' },
    timezone: 'Europe/Istanbul',
    risk_modes: Object.fromEntries(Object.entries(MODES).map(([k, v]) => [k, { label: v.label, description: v.description }])),
  }
}

export async function leagues() {
  return LEAGUES.map((l) => ({ id: l.id, code: l.code, name: l.name, country: l.country }))
}

export async function fixtures() {
  const now = Date.now()
  const all = []
  for (const lg of LEAGUES) {
    const odds = oddsOf(lg)
    for (const f of fixturesOf(lg)) {
      const base = odds[f.id].base
      all.push({
        ...applyStatus(f, now),
        preview_odds: { 1: base['1'], X: base.X, 2: base['2'] },
        analysis_status: { balanced: analyzed.has(`${f.id}:balanced`), high_odds: analyzed.has(`${f.id}:high_odds`) },
      })
    }
  }
  all.sort((a, b) => a.timestamp - b.timestamp || a.league_id - b.league_id || a.id - b.id)
  return { count: all.length, range: 'week', fixtures: all, errors: [] }
}

export async function analysis(id, mode, refresh = false) {
  if (!MODES[mode]) throw new Error(`Geçersiz risk modu: ${mode}`)
  const key = `an:${id}:${mode}`
  const hit = memo.get(key)
  if (hit && !refresh) return { ...hit, meta: { ...hit.meta, cached: true } }
  await wait(hit ? 250 : 450) // gerçek akıştaki gecikmeyi hissettirmek için

  const lg = LEAGUES_BY_ID[Math.floor(id / 10_000_000)]
  const raw = lg && fixturesOf(lg).find((f) => f.id === id)
  if (!raw) throw new Error(`Maç bulunamadı: ${id}`)
  const fx = applyStatus(raw)
  const asOf = todayKey()
  const stats = cached(`st:${id}:${asOf}`, () => statsBundle(lg, raw, asOf))
  const base = oddsOf(lg)[id].base

  const modelBase = runModel(lg, stats, base)
  const absences = stats.injuries
  const news = absencesAndNews(raw)[1]
  const modelFinal = runModel(lg, stats, base, absenceMultipliers([...absences, ...news]))
  const selection = select(mode, modelFinal.candidates, modelFinal.xg.consistency)
  const pick = selection.ranked[0]

  const result = {
    match: fx,
    mode: { key: mode, label: MODES[mode].label, description: MODES[mode].description },
    analysis: {
      primary_pick: pick.label,
      market: marketName(pick),
      odds: pick.odds,
      confidence_score: pick.confidence_score,
      risk_level: pick.risk_level,
      value_edge_percent: round(pick.edge * 100, 1),
      reasoning_bullets: reasoning(fx, pick, modelBase, modelFinal, stats),
      key_absences: absences.map(formatAbsence).slice(0, 8),
      risk_warnings: riskWarnings(fx, mode, pick, modelFinal, stats, absences, selection.notes),
      alternatives: selection.ranked.slice(1, 3).map(altEntry),
    },
    model: {
      lambda_home: modelFinal.lambda_home, lambda_away: modelFinal.lambda_away,
      base_lambda_home: modelBase.lambda_home, base_lambda_away: modelBase.lambda_away,
      multipliers: modelFinal.multipliers, consistency: modelFinal.xg.consistency,
      weights: modelFinal.xg.weights, league_avg: modelFinal.xg.league_avg, breakdown: modelFinal.xg.breakdown,
      probabilities: Object.fromEntries(MAIN_KEYS.map((k) => [k, modelFinal.probs[k]])),
      base_probabilities: Object.fromEntries(MAIN_KEYS.map((k) => [k, modelBase.probs[k]])),
      top_scores: modelFinal.top_scores, matrix: modelFinal.display_matrix,
    },
    odds: { available: true, bookmakers: oddsOf(lg)[id].bookmakers, source: 'demo' },
    stats: { home: stats.home, away: stats.away, h2h: stats.h2h },
    news: { provider: 'demo', summary: [...news.map((n) => n.text), ...absences.map(formatAbsence)], sources: [], queries: [] },
    meta: {
      source: 'demo', ai_engine: 'demo-synthesis', cached: false, fallback: selection.fallback,
      generated_at: new Date().toISOString(), warnings: [],
    },
  }
  result.picks = {
    primary: pickMeta(result.analysis.primary_pick, modelFinal),
    alternatives: result.analysis.alternatives.map((a) => pickMeta(a.pick, modelFinal)).filter(Boolean),
  }
  result.markets = marketRows(modelFinal.candidates, new Set(selection.ranked.filter((c) => !c.outside_band).map((c) => c.key)))
  memo.set(key, result)
  analyzed.add(`${id}:${mode}`)
  return result
}

export { addDays }
