// Backend'siz (tek dosya HTML) demo: /api uç noktalarının tarayıcı içi karşılığı.
// Analiz akışı backend/app/services/analyzer.py + synthesis.py ile aynıdır.
import { ALL_MARKETS, MODES, absenceMultipliers, round, runModel, select } from './engine'
import { LEAGUES, LEAGUES_BY_ID, absencesAndNews, addDays, applyStatus, fixtureOdds, leagueFixtures, statsBundle, todayKey } from './mock'

const GROUP_ORDER = ['Maç Sonucu', 'Çifte Şans', 'Alt / Üst', 'Karşılıklı Gol', 'Kombine']
const KEY_ORDER = ALL_MARKETS.map((m) => m.key)
const MAIN_KEYS = ['1', 'X', '2', '1X', 'X2', 'O1.5', 'O2.5', 'U2.5', 'BTTS_Y', 'BTTS_N']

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

// ---- Sentez (synthesis.py) -------------------------------------------------
const FORBIDDEN = [
  [/%\s*100|yüzde\s*yüz/gi, 'yüksek olasılık'],
  [/kesinlikle/gi, 'büyük olasılıkla'],
  [/(^|\s)kesin(?=\s|$|[.,;])/gi, '$1güçlü'],
  [/garanti\S*/gi, 'güçlü'],
]
const sanitize = (t) => FORBIDDEN.reduce((s, [re, rep]) => s.replace(re, rep), t).trim()
const pct = (x) => `%${(x * 100).toFixed(1)}`
const sgn = (x) => `${x >= 0 ? '+' : ''}${x.toFixed(1)}`
const avg = (a) => (a.length ? a.reduce((s, v) => s + v, 0) / a.length : 0)
const wdl = (ms) => ['W', 'D', 'L'].map((r) => ms.filter((m) => m.result === r).length)

function supportText(c) {
  const s = c.support
  const parts = []
  if (s.form_n) parts.push(`ilgili son ${s.form_n} iç/dış saha maçında ${s.form_hits} kez`)
  if (s.h2h_n) parts.push(`son ${s.h2h_n} H2H maçında ${s.h2h_hits} kez`)
  return parts.length ? `${parts.join(', ')} gerçekleşti` : 'geçmiş veri sınırlı'
}
const marketName = (c) => (c.group === 'Kombine' ? 'Kombine (Sonuç + Gol)' : c.group)
const formatAbsence = (a) => sanitize(`${a.team}: ${a.player} — ${a.status}${a.detail ? ` (${a.detail})` : ''}`)
const altEntry = (c) => ({
  pick: c.label, odds: c.odds, confidence_score: c.confidence_score,
  short_reason: sanitize(`Model ${pct(c.p)}, oran ${c.odds.toFixed(2)}, value ${sgn(c.edge * 100)}%; ${supportText(c)}.`),
})

function riskWarnings(fx, mode, pick, model, stats, absences, notes) {
  const w = [...notes]
  const p = model.probs
  if (pick.key.split('&').some((x) => x === '1' || x === '2') && p.X >= 0.26)
    w.push(`Beraberlik olasılığı ${pct(p.X)}: maç sonucu bileşeni için ciddi risk.`)
  if (pick.odds_source === 'estimated')
    w.push('Bu seçenek için piyasada oran bulunamadı; oran modelden tahmin edildi, bahis sitesindeki güncel oranı kontrol edin.')
  const cons = model.xg.consistency
  if (cons < 0.75) w.push(`Sezon geneli ile son form arasında belirgin fark var (tutarlılık ${pct(cons)}); performans dalgalı.`)
  const seasonN = ['home', 'away'].reduce((s, side) => s + stats[side].season.played_home + stats[side].season.played_away, 0)
  if (seasonN < 12) w.push('Sezon başı / küçük örneklem: istatistikler yanıltıcı olabilir.')
  if (absences.length >= 3) w.push(`Toplam ${absences.length} kadro eksiği/şüphesi var; ilk 11 netleşmeden oranlar değişebilir.`)
  if (mode === 'high_odds') w.push('Yüksek oranlı tercih: tutma olasılığı düşüktür; kasanın küçük bir yüzdesiyle oynanmalı.')
  if (fx.status !== 'NS') w.push('Maç başladı veya bitti; analiz maç öncesi verilere dayanır.')
  w.push('Futbolda sürpriz her zaman mümkündür; hiçbir tahmin risksiz değildir.')
  return [...new Set(w.map(sanitize))].slice(0, 6)
}

function reasoning(fx, pick, base, final, stats) {
  const home = fx.home.name
  const away = fx.away.name
  const lh = final.lambda_home
  const la = final.lambda_away
  const b = [
    `Poisson modeli (sezon %40 + son 5 iç/dış saha formu %60): beklenen gol ${home} ${lh.toFixed(2)} – ${la.toFixed(2)} ${away}, toplam ${(lh + la).toFixed(2)}.`,
    `${pick.label} için model olasılığı ${pct(pick.p)}; ${pick.odds.toFixed(2)} oranının ima ettiği olasılık ${pct(1 / pick.odds)} → value ${sgn(pick.edge * 100)}%.`,
    `İstatistik desteği: bu tahmin ${supportText(pick)}.`,
  ]
  const hf = stats.home.venue_form
  const af = stats.away.venue_form
  if (hf.length && af.length) {
    const [hw, hd, hl] = wdl(hf)
    const [aw, ad, al] = wdl(af)
    b.push(
      `${home} son ${hf.length} iç saha maçında ${hw}G ${hd}B ${hl}M (maç başı ${avg(hf.map((m) => m.gf)).toFixed(1)} attı / ${avg(hf.map((m) => m.ga)).toFixed(1)} yedi); ` +
        `${away} son ${af.length} dış saha maçında ${aw}G ${ad}B ${al}M (${avg(af.map((m) => m.gf)).toFixed(1)} / ${avg(af.map((m) => m.ga)).toFixed(1)}).`
    )
  }
  const before = base.probs[pick.key]
  const after = final.probs[pick.key]
  b.push(
    Math.abs(after - before) >= 0.005
      ? `Kadro/gündem revizyonu: ${pick.label} olasılığı ${pct(before)} → ${pct(after)} olarak güncellendi.`
      : 'Kadro/gündem haberleri bu tahmini anlamlı şekilde etkilemiyor.'
  )
  return b.map(sanitize).slice(0, 5)
}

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

function marketRows(candidates, bandKeys) {
  return candidates
    .map((c) => ({
      key: c.key, label: c.label, group: c.group, p: c.p, odds: c.odds, odds_source: c.odds_source,
      implied: c.implied, edge: c.edge, support: c.support, in_band: bandKeys.has(c.key),
    }))
    .sort((a, b) => GROUP_ORDER.indexOf(a.group) - GROUP_ORDER.indexOf(b.group) || KEY_ORDER.indexOf(a.key) - KEY_ORDER.indexOf(b.key))
}

function pickMeta(label, model) {
  const c = model.candidates.find((x) => x.label === label)
  if (!c) return null
  return { key: c.key, label: c.label, market: c.group, odds: c.odds, odds_source: c.odds_source, p_model: c.p, p_final: c.p, support: c.support }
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
