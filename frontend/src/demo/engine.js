// Tarayıcı içi motor: backend/app/engine (poisson.py, markets.py, model.py, risk.py) birebir JS karşılığı.

const SEASON_WEIGHT = 0.4
const FORM_WEIGHT = 0.6
const MAX_GOALS = 10
const LAMBDA_MIN = 0.15
const LAMBDA_MAX = 4.2
export const ESTIMATED_MARGIN = 0.07

export const round = (x, n = 0) => {
  const f = 10 ** n
  return Math.round(x * f) / f
}
const clip = (x, lo = 0, hi = 1) => Math.max(lo, Math.min(hi, x))
const avg = (a) => (a.length ? a.reduce((s, v) => s + v, 0) / a.length : null)

// ---- Poisson ---------------------------------------------------------------
function pmf(k, lam) {
  let f = 1
  for (let i = 2; i <= k; i++) f *= i
  return (Math.exp(-lam) * lam ** k) / f
}

const shrink = (v, n, prior, k) => (v == null || n <= 0 ? prior : (v * n + prior * k) / (n + k))

function blend(seasonAvg, played, formValues, leagueAvg) {
  const seasonAdj = shrink(seasonAvg, played, leagueAvg, 3)
  const formAdj = formValues.length ? shrink(avg(formValues), formValues.length, seasonAdj, 1) : seasonAdj
  return {
    season: round(seasonAdj, 3),
    form: round(formAdj, 3),
    blended: SEASON_WEIGHT * seasonAdj + FORM_WEIGHT * formAdj,
    form_n: formValues.length,
  }
}

const clampLambda = (x) => Math.max(LAMBDA_MIN, Math.min(LAMBDA_MAX, x))

export function expectedGoals(home, away, league) {
  const lh = league.avg_home
  const la = league.avg_away
  const hs = home.season || {}
  const as = away.season || {}
  const hf = home.venue_form || []
  const af = away.venue_form || []
  const homeAtt = blend(hs.gf_home, hs.played_home || 0, hf.map((m) => m.gf), lh)
  const homeDef = blend(hs.ga_home, hs.played_home || 0, hf.map((m) => m.ga), la)
  const awayAtt = blend(as.gf_away, as.played_away || 0, af.map((m) => m.gf), la)
  const awayDef = blend(as.ga_away, as.played_away || 0, af.map((m) => m.ga), lh)

  const lamH = clampLambda((homeAtt.blended * awayDef.blended) / lh)
  const lamA = clampLambda((awayAtt.blended * homeDef.blended) / la)
  const lsH = (homeAtt.season * awayDef.season) / lh
  const lsA = (awayAtt.season * homeDef.season) / la
  const lfH = (homeAtt.form * awayDef.form) / lh
  const lfA = (awayAtt.form * homeDef.form) / la
  const diff = Math.abs(lsH - lfH) + Math.abs(lsA - lfA)
  const consistency = Math.max(0, 1 - diff / Math.max(0.5, lsH + lsA))
  return {
    lambda_home: round(lamH, 3),
    lambda_away: round(lamA, 3),
    consistency: round(consistency, 3),
    weights: { season: SEASON_WEIGHT, form: FORM_WEIGHT },
    league_avg: { home: lh, away: la },
    breakdown: {
      home_attack: homeAtt, home_defence: homeDef, away_attack: awayAtt, away_defence: awayDef,
      season_only: { home: round(lsH, 3), away: round(lsA, 3) },
      form_only: { home: round(lfH, 3), away: round(lfA, 3) },
    },
  }
}

export function scoreMatrix(lh, la) {
  const ph = Array.from({ length: MAX_GOALS + 1 }, (_, i) => pmf(i, lh))
  const pa = Array.from({ length: MAX_GOALS + 1 }, (_, j) => pmf(j, la))
  const m = ph.map((x) => pa.map((y) => x * y))
  const total = m.flat().reduce((s, v) => s + v, 0)
  return m.map((row) => row.map((v) => v / total))
}

export function prob(matrix, pred) {
  let s = 0
  for (let h = 0; h < matrix.length; h++) for (let a = 0; a < matrix[h].length; a++) if (pred(h, a)) s += matrix[h][a]
  return s
}

function topScorelines(matrix, n = 6) {
  const cells = []
  matrix.forEach((row, h) => row.forEach((p, a) => cells.push([p, h, a])))
  cells.sort((x, y) => y[0] - x[0])
  return cells.slice(0, n).map(([p, h, a]) => ({ score: `${h}-${a}`, p: round(p, 4) }))
}

const displayMatrix = (m, size = 6) => m.slice(0, size).map((row) => row.slice(0, size).map((v) => round(v, 4)))

// ---- Piyasalar -------------------------------------------------------------
const mk = (key, label, group, predicate, components = [], kind = 'base') => ({ key, label, group, predicate, components, kind })

export const BASE = {
  1: mk('1', 'MS 1', 'Maç Sonucu', (h, a) => h > a),
  X: mk('X', 'MS X', 'Maç Sonucu', (h, a) => h === a),
  2: mk('2', 'MS 2', 'Maç Sonucu', (h, a) => h < a),
  'O1.5': mk('O1.5', '1.5 Üst', 'Alt / Üst', (h, a) => h + a >= 2),
  'U1.5': mk('U1.5', '1.5 Alt', 'Alt / Üst', (h, a) => h + a <= 1),
  'O2.5': mk('O2.5', '2.5 Üst', 'Alt / Üst', (h, a) => h + a >= 3),
  'U2.5': mk('U2.5', '2.5 Alt', 'Alt / Üst', (h, a) => h + a <= 2),
  'O3.5': mk('O3.5', '3.5 Üst', 'Alt / Üst', (h, a) => h + a >= 4),
  'U3.5': mk('U3.5', '3.5 Alt', 'Alt / Üst', (h, a) => h + a <= 3),
  BTTS_Y: mk('BTTS_Y', 'KG Var', 'Karşılıklı Gol', (h, a) => h > 0 && a > 0),
  BTTS_N: mk('BTTS_N', 'KG Yok', 'Karşılıklı Gol', (h, a) => h === 0 || a === 0),
}
export const BASE_KEYS = ['1', 'X', '2', 'O1.5', 'U1.5', 'O2.5', 'U2.5', 'O3.5', 'U3.5', 'BTTS_Y', 'BTTS_N']

const DOUBLE = {
  '1X': mk('1X', 'Çifte Şans 1X', 'Çifte Şans', (h, a) => h >= a, ['1', 'X'], 'double'),
  X2: mk('X2', 'Çifte Şans X2', 'Çifte Şans', (h, a) => h <= a, ['X', '2'], 'double'),
  12: mk('12', 'Çifte Şans 12', 'Çifte Şans', (h, a) => h !== a, ['1', '2'], 'double'),
}
const DOUBLE_KEYS = ['1X', 'X2', '12']

const any = (k) => BASE[k] || DOUBLE[k]
const combo = (k1, k2, label) =>
  mk(`${k1}&${k2}`, label, 'Kombine', (h, a) => any(k1).predicate(h, a) && any(k2).predicate(h, a), [k1, k2], 'combo')

const COMBO_LIST = [
  combo('1X', 'O1.5', '1X ve 1.5 Üst'), combo('X2', 'O1.5', 'X2 ve 1.5 Üst'),
  combo('1', 'O1.5', 'MS 1 ve 1.5 Üst'), combo('2', 'O1.5', 'MS 2 ve 1.5 Üst'),
  combo('1X', 'U3.5', '1X ve 3.5 Alt'), combo('X2', 'U3.5', 'X2 ve 3.5 Alt'),
  combo('1', 'BTTS_Y', 'MS 1 ve KG Var'), combo('2', 'BTTS_Y', 'MS 2 ve KG Var'),
  combo('1', 'O2.5', 'MS 1 ve 2.5 Üst'), combo('2', 'O2.5', 'MS 2 ve 2.5 Üst'),
  combo('BTTS_Y', 'O2.5', 'KG Var ve 2.5 Üst'), combo('X', 'BTTS_Y', 'MS X ve KG Var'),
]
export const ALL_MARKETS = [...BASE_KEYS.map((k) => BASE[k]), ...DOUBLE_KEYS.map((k) => DOUBLE[k]), ...COMBO_LIST]

function marketProbabilities(matrix) {
  const out = {}
  for (const m of ALL_MARKETS) out[m.key] = round(prob(matrix, m.predicate), 4)
  return out
}

function buildOdds(baseOdds, probs) {
  baseOdds = baseOdds || {}
  const implied = {}
  for (const k of BASE_KEYS) {
    const o = baseOdds[k]
    implied[k] = o && o > 1 ? [1 / o, 'market'] : [Math.min(0.97, probs[k] * (1 + ESTIMATED_MARGIN)), 'estimated']
  }
  for (const k of DOUBLE_KEYS) {
    const [c1, c2] = DOUBLE[k].components
    const [i1, s1] = implied[c1]
    const [i2, s2] = implied[c2]
    implied[k] = [Math.min(0.97, i1 + i2), s1 === 'market' && s2 === 'market' ? 'derived' : 'estimated']
  }
  for (const m of COMBO_LIST) {
    const [c1, c2] = m.components
    const [i1, s1] = implied[c1]
    const [i2, s2] = implied[c2]
    const p1 = probs[c1]
    const p2 = probs[c2]
    const corr = p1 * p2 > 0 ? probs[m.key] / (p1 * p2) : 1
    implied[m.key] = [Math.min(0.97, i1 * i2 * corr), s1 !== 'estimated' && s2 !== 'estimated' ? 'derived' : 'estimated']
  }
  const out = {}
  for (const [k, [imp, src]] of Object.entries(implied)) {
    const odds = k in baseOdds && src === 'market' ? round(baseOdds[k], 2) : imp > 0 ? round(Math.max(1.01, 1 / imp), 2) : 50
    out[k] = { odds, source: src, implied: round(1 / odds, 4) }
  }
  return out
}

function supportFor(market, homeForm, awayForm, h2h, homeName) {
  let formHits = 0
  let formN = 0
  for (const m of homeForm) { formN++; formHits += market.predicate(m.gf, m.ga) ? 1 : 0 }
  for (const m of awayForm) { formN++; formHits += market.predicate(m.ga, m.gf) ? 1 : 0 }
  let h2hHits = 0
  let h2hN = 0
  for (const g of h2h) {
    if (g.home_goals == null) continue
    h2hN++
    const hit = g.home === homeName ? market.predicate(g.home_goals, g.away_goals) : market.predicate(g.away_goals, g.home_goals)
    h2hHits += hit ? 1 : 0
  }
  const formRate = formN ? formHits / formN : 0.5
  const h2hRate = h2hN ? h2hHits / h2hN : null
  const rate = h2hRate == null ? formRate : 0.75 * formRate + 0.25 * h2hRate
  return { rate: round(rate, 3), form_hits: formHits, form_n: formN, h2h_hits: h2hHits, h2h_n: h2hN }
}

// ---- Model -----------------------------------------------------------------
const MAX_ADJ = 0.25

export function absenceMultipliers(items) {
  const att = { home: 0, away: 0 }
  const def = { home: 0, away: 0 }
  for (const it of items) {
    const imp = it.impact
    if (!imp || !(it.side in att) || !imp.value) continue
    if (imp.type === 'attack' || imp.type === 'both') att[it.side] += imp.value
    if (imp.type === 'defence' || imp.type === 'both') def[it.side] += imp.value * (imp.type === 'both' ? 0.6 : 1)
  }
  return {
    home: round((1 - Math.min(MAX_ADJ, att.home)) * (1 + Math.min(MAX_ADJ, def.away)), 4),
    away: round((1 - Math.min(MAX_ADJ, att.away)) * (1 + Math.min(MAX_ADJ, def.home)), 4),
  }
}

export function runModel(league, stats, baseOdds, multipliers) {
  const xg = expectedGoals(stats.home, stats.away, league)
  const mult = multipliers || { home: 1, away: 1 }
  const lh = round(xg.lambda_home * mult.home, 3)
  const la = round(xg.lambda_away * mult.away, 3)
  const matrix = scoreMatrix(lh, la)
  const probs = marketProbabilities(matrix)
  const odds = buildOdds(baseOdds, probs)
  const hf = stats.home.venue_form || []
  const af = stats.away.venue_form || []
  const candidates = ALL_MARKETS.map((m) => ({
    key: m.key, label: m.label, group: m.group, kind: m.kind,
    p: probs[m.key], odds: odds[m.key].odds, odds_source: odds[m.key].source, implied: odds[m.key].implied,
    edge: round(probs[m.key] * odds[m.key].odds - 1, 4),
    support: supportFor(m, hf, af, stats.h2h || [], stats.home.team.name),
  }))
  return {
    xg, lambda_home: lh, lambda_away: la, multipliers: mult, matrix,
    display_matrix: displayMatrix(matrix), top_scores: topScorelines(matrix), probs, candidates,
  }
}

// ---- Risk profili ----------------------------------------------------------
export const MODES = {
  balanced: {
    label: 'Dengeli & Mantıklı', odds_min: 1.45, odds_max: 1.85, odds_flex_max: 1.95, min_prob: 0.62, hard_min_odds: 1.2,
    description: 'Hedef oran 1.45–1.85 (esnek tavan 1.95), model olasılığı %62+, düşük varyans.',
  },
  high_odds: {
    label: 'Yüksek Oran & Value', odds_min: 2.3, odds_max: 4.5, min_value: 1.05,
    description: 'Hedef oran 2.30–4.50, Olasılık × Oran > 1.05 (pozitif value).',
  },
}

export const riskLevel = (p) => (p >= 0.62 ? 'Düşük' : p >= 0.42 ? 'Orta' : 'Yüksek')

export function confidence(mode, c, consistency) {
  const { p, edge } = c
  const sup = c.support.rate
  let score
  if (mode === 'balanced') {
    const raw = 0.55 * p + 0.22 * sup + 0.13 * consistency + 0.1 * clip((edge + 0.05) / 0.15)
    score = 1 + 9 * clip((raw - 0.3) / 0.55)
  } else {
    const raw = 0.35 * clip(p / 0.55) + 0.3 * clip(edge / 0.3) + 0.2 * sup + 0.15 * consistency
    score = Math.min(8, 1 + 9 * clip((raw - 0.15) / 0.8))
  }
  if (c.odds_source === 'estimated') score -= 0.6
  return round(clip(score, 1, 9.5), 1)
}

function balancedScore(c, consistency, flex) {
  let s = 0.6 * c.p + 0.22 * c.support.rate + 0.1 * consistency + 0.08 * clip(c.edge + 0.1, 0, 0.3)
  if (flex) s -= 0.03
  if (c.odds_source === 'estimated') s -= 0.04
  return s
}

function valueScore(c) {
  let s = 0.5 * clip(c.edge / 0.4) + 0.3 * clip(c.p / 0.45) + 0.2 * c.support.rate
  if (c.odds_source === 'estimated') s -= 0.1
  return s
}

export function select(mode, candidates, consistency) {
  const cfg = MODES[mode]
  const notes = []
  let fallback = false
  let pool = []
  if (mode === 'balanced') {
    for (const c of candidates) {
      if (c.odds < cfg.hard_min_odds || c.p < cfg.min_prob) continue
      if (c.odds >= cfg.odds_min && c.odds <= cfg.odds_max) pool.push([balancedScore(c, consistency, false), c])
      else if (c.odds > cfg.odds_max && c.odds <= cfg.odds_flex_max) pool.push([balancedScore(c, consistency, true), c])
    }
    if (!pool.length) {
      fallback = true
      pool = candidates.filter((c) => c.odds >= 1.3 && c.odds <= 1.95 && c.p >= 0.55).map((c) => [balancedScore(c, consistency, true), c])
      notes.push('Dengeli bant (1.45–1.85, %62+) kriterlerine tam uyan seçenek yok; kriterler esnetildi.')
    }
    if (!pool.length) {
      pool = candidates.filter((c) => c.odds >= cfg.hard_min_odds).map((c) => [c.p, c])
      notes.push('Bu maç dengeli profile uygun değil; pas geçmek veya düşük tutarla oynamak düşünülmeli.')
    }
  } else {
    pool = candidates
      .filter((c) => c.odds >= cfg.odds_min && c.odds <= cfg.odds_max && c.p * c.odds > cfg.min_value)
      .map((c) => [valueScore(c), c])
    if (!pool.length) {
      fallback = true
      pool = candidates.filter((c) => c.odds >= 2 && c.odds <= 5).map((c) => [c.p * c.odds, c])
      notes.push('Pozitif value (Olasılık × Oran > 1.05) şartını sağlayan yüksek oranlı seçenek bulunamadı; en yakın değerli seçenek gösteriliyor — pas geçmek mantıklı olabilir.')
    }
    if (!pool.length) pool = candidates.filter((c) => c.odds >= 1.8).map((c) => [c.p * c.odds, c])
  }
  pool.sort((a, b) => b[0] - a[0])
  const ranked = pool.map(([score, c]) => ({
    ...c, score: round(score, 4), confidence_score: confidence(mode, c, consistency), risk_level: riskLevel(c.p),
  }))
  if (ranked.length < 3) {
    const used = new Set(ranked.map((r) => r.key))
    const rest =
      mode === 'balanced'
        ? candidates.filter((c) => !used.has(c.key) && c.odds >= 1.25 && c.odds <= 2.2).sort((a, b) => b.p - a.p)
        : candidates.filter((c) => !used.has(c.key) && c.odds >= 1.9 && c.odds <= 6).sort((a, b) => b.p * b.odds - a.p * a.odds)
    for (const c of rest.slice(0, 3 - ranked.length)) {
      ranked.push({ ...c, score: 0, confidence_score: confidence(mode, c, consistency), risk_level: riskLevel(c.p), outside_band: true })
    }
  }
  return { ranked, fallback, notes }
}
