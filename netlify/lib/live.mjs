// Canlı mod: API-Football + The Odds API + Gemini. backend/app/services/{football_api,odds_api,gemini,data,analyzer}.py karşılığı.
import { MODES, absenceMultipliers, confidence, riskLevel, round, runModel, select } from '../../frontend/src/demo/engine.js'
import { LEAGUES, LEAGUES_BY_ID, addDays, todayKey } from '../../frontend/src/demo/mock.js'
import {
  MAIN_KEYS, altEntry, formatAbsence, marketName, marketRows, pickMeta, reasoning, riskWarnings, sanitize,
} from '../../frontend/src/demo/synthesis.js'
import { cacheGet, cacheHas, cachePut, noteQuota } from './store.mjs'
import { currentSeason } from './settings.mjs'

const TZ = 'Europe/Istanbul'
const HOUR = 3600e3
const STATS_TTL = 6 * HOUR
const ODDS_TTL = 6 * HOUR
const ANALYSIS_TTL = 4 * HOUR
const MATCHDAY_WINDOW = 48 * HOUR

export class ProviderError extends Error {}

const ODDS_KEYS = {
  203: 'soccer_turkey_super_league', 39: 'soccer_epl', 140: 'soccer_spain_la_liga', 78: 'soccer_germany_bundesliga',
  135: 'soccer_italy_serie_a', 61: 'soccer_france_ligue_one', 88: 'soccer_netherlands_eredivisie',
  94: 'soccer_portugal_primeira_liga', 144: 'soccer_belgium_first_div', 179: 'soccer_spl',
}

const STATUS_LABELS = {
  TBD: 'Saat belirsiz', NS: 'Başlamadı', '1H': 'Canlı', HT: 'Devre arası', '2H': 'Canlı', ET: 'Uzatma', BT: 'Ara',
  P: 'Penaltılar', LIVE: 'Canlı', INT: 'Durduruldu', SUSP: 'Askıya alındı', FT: 'Bitti', AET: 'Bitti (UZ)',
  PEN: 'Bitti (PEN)', PST: 'Ertelendi', CANC: 'İptal', ABD: 'Yarıda kaldı', AWD: 'Hükmen', WO: 'Hükmen',
}
const FINISHED = new Set(['FT', 'AET', 'PEN', 'AWD', 'WO'])
const pub = (lg) => ({ id: lg.id, code: lg.code, name: lg.name, country: lg.country })
const result = (gf, ga) => (gf > ga ? 'W' : gf === ga ? 'D' : 'L')
const prefix = 'live'

// ---- HTTP ------------------------------------------------------------------
async function http(url, { headers = {}, method = 'GET', body, timeout = 15000 } = {}) {
  const ctrl = new AbortController()
  const t = setTimeout(() => ctrl.abort(), timeout)
  try {
    return await fetch(url, { method, headers, body, signal: ctrl.signal })
  } catch (e) {
    throw new ProviderError(`${new URL(url).host} bağlantı hatası: ${e.name === 'AbortError' ? 'zaman aşımı' : e.message}`)
  } finally {
    clearTimeout(t)
  }
}

// ---- Takım adı eşleştirme (normalize.py) ----------------------------------
const STOP = new Set(['fc', 'cf', 'sc', 'ac', 'afc', 'as', 'sk', 'fk', 'bk', 'club', 'de', 'cd', 'ud', 'rc', 'sv', 'vfb', 'vfl', 'tsg', 'ssc', 'us', 'the', 'calcio', 'sad', '1', 'football', 'jk', 'kv', 'rsc', 'krc', 'ss'])
const ALIASES = {
  wolves: 'wolverhampton', 'wolverhampton wanderers': 'wolverhampton', 'man united': 'manchester united',
  'man utd': 'manchester united', 'man city': 'manchester city', spurs: 'tottenham hotspur', tottenham: 'tottenham hotspur',
  'bayern munich': 'bayern munchen', 'inter milan': 'inter', internazionale: 'inter', psg: 'paris saint germain',
  'paris sg': 'paris saint germain', 'athletic bilbao': 'athletic', 'sporting lisbon': 'sporting', 'sporting cp': 'sporting',
  hearts: 'heart of midlothian', 'union sg': 'union saint gilloise', 'istanbul basaksehir': 'basaksehir', rizespor: 'caykur rizespor',
}
function fold(s) {
  return (s || '').replace(/İ/g, 'i').replace(/I/g, 'ı').toLowerCase().replace(/ı/g, 'i').normalize('NFKD').replace(/[̀-ͯ]/g, '')
}
function teamKey(name) {
  let s = fold(name).replace(/[^a-z0-9 ]/g, ' ').split(/\s+/).filter(Boolean).join(' ')
  s = ALIASES[s] || s
  return s.split(' ').filter((t) => !STOP.has(t)).join(' ') || s
}
function dice(a, b) {
  const grams = (s) => { const m = new Map(); for (let i = 0; i < s.length - 1; i++) { const g = s.slice(i, i + 2); m.set(g, (m.get(g) || 0) + 1) } return m }
  const A = grams(a); const B = grams(b); let inter = 0
  for (const [g, n] of A) inter += Math.min(n, B.get(g) || 0)
  const total = Math.max(1, a.length - 1 + b.length - 1)
  return (2 * inter) / total
}
export function nameSimilarity(a, b) {
  const ka = teamKey(a); const kb = teamKey(b)
  if (!ka || !kb) return 0
  if (ka === kb) return 1
  if (ka.includes(kb) || kb.includes(ka)) return 0.92
  const ta = new Set(ka.split(' ')); const tb = new Set(kb.split(' '))
  const inter = [...ta].filter((x) => tb.has(x)).length
  return Math.max(dice(ka, kb), inter / new Set([...ta, ...tb]).size)
}
function matchOddsEvent(fx, events) {
  const ko = Date.parse(fx.kickoff)
  let best = null; let bestScore = 0
  for (const ev of events) {
    const ct = Date.parse(ev.commence_time)
    if (!Number.isFinite(ct) || Math.abs(ct - ko) > 3 * HOUR) continue
    const s = (nameSimilarity(fx.home.name, ev.home_team) + nameSimilarity(fx.away.name, ev.away_team)) / 2
    if (s > bestScore) { best = ev; bestScore = s }
  }
  return bestScore >= 0.55 ? best : null
}

// ---- API-Football ------------------------------------------------------------
async function af(cfg, path, params) {
  const url = `https://v3.football.api-sports.io${path}?${new URLSearchParams(params)}`
  const r = await http(url, { headers: { 'x-apisports-key': cfg.keys.football } })
  const remaining = r.headers.get('x-ratelimit-requests-remaining')
  if (remaining != null) noteQuota('api-football', `günlük kalan=${remaining}`)
  if (r.status !== 200) throw new ProviderError(`API-Football HTTP ${r.status}`)
  const data = await r.json()
  const errs = data.errors
  if (errs && (Array.isArray(errs) ? errs.length : Object.keys(errs).length)) {
    throw new ProviderError(`API-Football: ${Object.values(errs).join(' ')}`)
  }
  return data.response ?? []
}

const toIstanbulIso = (iso) => {
  const ms = Date.parse(iso)
  const d = new Date(ms + 3 * HOUR).toISOString().slice(0, 19)
  return `${d}+03:00`
}

async function fetchFixtures(cfg, lg, start, end) {
  const rows = await af(cfg, '/fixtures', { league: lg.id, season: currentSeason(cfg), from: start, to: end, timezone: TZ })
  return rows
    .map((row) => {
      const f = row.fixture; const t = row.teams; const g = row.goals || {}
      const code = f.status?.short || 'NS'
      const kickoff = toIstanbulIso(f.date)
      return {
        id: f.id, league_id: lg.id, league: pub(lg), round: row.league?.round || '',
        kickoff, timestamp: Math.floor(Date.parse(kickoff) / 1000),
        status: code, status_label: STATUS_LABELS[code] || code, minute: f.status?.elapsed ?? null,
        venue: f.venue?.name || '',
        home: { id: t.home.id, name: t.home.name, logo: t.home.logo || null },
        away: { id: t.away.id, name: t.away.name, logo: t.away.logo || null },
        score: { home: g.home ?? null, away: g.away ?? null },
      }
    })
    .sort((a, b) => a.timestamp - b.timestamp || a.id - b.id)
}

const num = (v) => (v === null || v === undefined || v === '' || Number.isNaN(Number(v)) ? null : Number(v))

async function teamSeason(cfg, leagueId, teamId) {
  let r = await af(cfg, '/teams/statistics', { league: leagueId, season: currentSeason(cfg), team: teamId })
  if (Array.isArray(r)) r = r[0] || {}
  const gf = r.goals?.for?.average || {}; const ga = r.goals?.against?.average || {}; const pl = r.fixtures?.played || {}
  return {
    season: {
      played_home: Number(pl.home || 0), played_away: Number(pl.away || 0),
      gf_home: num(gf.home), ga_home: num(ga.home), gf_away: num(gf.away), ga_away: num(ga.away),
    },
    form_raw: (r.form || '').slice(-5).split('').reverse().join(''),
  }
}

async function teamHistory(cfg, teamId) {
  const rows = await af(cfg, '/fixtures', { team: teamId, last: 15, timezone: TZ })
  const out = []
  for (const row of rows) {
    if (!FINISHED.has(row.fixture?.status?.short)) continue
    const isHome = row.teams.home.id === teamId
    const gf = isHome ? row.goals.home : row.goals.away
    const ga = isHome ? row.goals.away : row.goals.home
    if (gf == null || ga == null) continue
    out.push({
      date: row.fixture.date.slice(0, 10), opponent: row.teams[isHome ? 'away' : 'home'].name, venue: isHome ? 'H' : 'A',
      gf, ga, result: result(gf, ga), competition: row.league?.name || '', league_id: row.league?.id,
    })
  }
  return out.sort((a, b) => (a.date < b.date ? 1 : -1))
}

async function headToHead(cfg, h, a) {
  const rows = await af(cfg, '/fixtures/headtohead', { h2h: `${h}-${a}`, last: 6 })
  return rows
    .map((r) => ({ date: r.fixture.date.slice(0, 10), home: r.teams.home.name, away: r.teams.away.name, home_goals: r.goals?.home ?? null, away_goals: r.goals?.away ?? null }))
    .sort((x, y) => (x.date < y.date ? 1 : -1))
}

async function injuries(cfg, fx) {
  const rows = await af(cfg, '/injuries', { fixture: fx.id })
  return rows.map((r) => {
    const reason = r.player?.reason || ''; const type = r.player?.type || ''
    const status = /suspend|card/i.test(reason) ? 'Cezalı' : /question|doubt/i.test(type) ? 'Şüpheli' : 'Sakat'
    return { team: r.team?.name || '', side: r.team?.id === fx.home.id ? 'home' : 'away', player: r.player?.name || '', status, detail: reason, impact: null }
  })
}

function venueForm(hist, venue, leagueId) {
  const same = hist.filter((m) => m.venue === venue && m.league_id === leagueId)
  return (same.length >= 3 ? same : hist.filter((m) => m.venue === venue)).slice(0, 5)
}

async function fetchStats(cfg, lg, fx) {
  const settled = await Promise.allSettled([
    teamSeason(cfg, lg.id, fx.home.id), teamSeason(cfg, lg.id, fx.away.id),
    teamHistory(cfg, fx.home.id), teamHistory(cfg, fx.away.id),
    headToHead(cfg, fx.home.id, fx.away.id), injuries(cfg, fx),
  ])
  const [hs, as, hh, ah, h2h, inj] = settled.map((s) => (s.status === 'fulfilled' ? s.value : null))
  if (!hs && !hh) throw new ProviderError(`İstatistik alınamadı: ${settled[0].reason?.message}`)
  const team = (st, hist, side, venue) => {
    const h = hist || []
    return {
      team: fx[side], season: st?.season || {}, history: h.slice(0, 10), recent_form: h.slice(0, 5),
      venue_form: venueForm(h, venue, lg.id), form_string: h.slice(0, 5).map((m) => m.result).join('') || st?.form_raw || '',
    }
  }
  return {
    home: team(hs, hh, 'home', 'H'), away: team(as, ah, 'away', 'A'),
    h2h: h2h || [], injuries: inj || [], source: 'live',
    warnings: settled.filter((s) => s.status === 'rejected').map((s) => s.reason?.message).slice(0, 2),
  }
}

// ---- The Odds API ------------------------------------------------------------
async function fetchOddsEvents(cfg, lg) {
  const key = ODDS_KEYS[lg.id]
  const url = `https://api.the-odds-api.com/v4/sports/${key}/odds?${new URLSearchParams({
    apiKey: cfg.keys.odds, regions: 'eu', markets: 'h2h,totals', oddsFormat: 'decimal', dateFormat: 'iso',
  })}`
  const r = await http(url)
  const remaining = r.headers.get('x-requests-remaining')
  if (remaining != null) noteQuota('the-odds-api', `aylık kalan kredi=${remaining}`)
  if (r.status === 404) return []
  if (r.status !== 200) throw new ProviderError(`The Odds API HTTP ${r.status}`)
  const events = await r.json()
  return events.map((ev) => {
    const prices = {}
    const push = (k, v) => (prices[k] ||= []).push(Number(v))
    for (const bk of ev.bookmakers || []) {
      for (const mk of bk.markets || []) {
        if (mk.key === 'h2h') {
          for (const o of mk.outcomes || []) {
            const k = o.name === ev.home_team ? '1' : o.name === ev.away_team ? '2' : o.name === 'Draw' ? 'X' : null
            if (k) push(k, o.price)
          }
        } else if (mk.key === 'totals') {
          for (const o of mk.outcomes || []) {
            if ([1.5, 2.5, 3.5].includes(o.point)) push(`${/over/i.test(o.name) ? 'O' : 'U'}${o.point}`, o.price)
          }
        }
      }
    }
    const base = Object.fromEntries(Object.entries(prices).map(([k, v]) => [k, round(v.reduce((s, x) => s + x, 0) / v.length, 3)]))
    return { home_team: ev.home_team, away_team: ev.away_team, commence_time: ev.commence_time, base, bookmakers: (ev.bookmakers || []).length }
  })
}

// ---- Gemini ------------------------------------------------------------------
const ANALYSIS_SCHEMA = {
  type: 'OBJECT',
  properties: {
    primary_pick: { type: 'STRING' }, market: { type: 'STRING' }, odds: { type: 'NUMBER' },
    confidence_score: { type: 'NUMBER' }, risk_level: { type: 'STRING', enum: ['Düşük', 'Orta', 'Yüksek'] },
    value_edge_percent: { type: 'NUMBER' },
    reasoning_bullets: { type: 'ARRAY', items: { type: 'STRING' } },
    key_absences: { type: 'ARRAY', items: { type: 'STRING' } },
    risk_warnings: { type: 'ARRAY', items: { type: 'STRING' } },
    alternatives: {
      type: 'ARRAY',
      items: {
        type: 'OBJECT',
        properties: { pick: { type: 'STRING' }, odds: { type: 'NUMBER' }, confidence_score: { type: 'NUMBER' }, short_reason: { type: 'STRING' } },
        required: ['pick', 'odds', 'confidence_score', 'short_reason'],
      },
    },
    adjusted_probability: { type: 'NUMBER' },
    news_summary: { type: 'ARRAY', items: { type: 'STRING' } },
  },
  required: ['primary_pick', 'market', 'odds', 'confidence_score', 'risk_level', 'value_edge_percent', 'reasoning_bullets', 'key_absences', 'risk_warnings', 'alternatives', 'adjusted_probability'],
}

async function gemini(cfg, body, timeout) {
  const url = `https://generativelanguage.googleapis.com/v1beta/models/${cfg.geminiModel}:generateContent`
  const r = await http(url, {
    method: 'POST', timeout,
    headers: { 'x-goog-api-key': cfg.keys.gemini, 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
  if (r.status !== 200) throw new ProviderError(`Gemini HTTP ${r.status}: ${(await r.text()).slice(0, 200)}`)
  const data = await r.json()
  if (!data.candidates?.length) throw new ProviderError('Gemini boş yanıt döndü')
  const text = (data.candidates[0].content?.parts || []).filter((p) => !p.thought).map((p) => p.text || '').join('').trim()
  return { data, text }
}

const kickoffText = (fx) => {
  const d = fx.kickoff
  return `${d.slice(8, 10)}.${d.slice(5, 7)}.${d.slice(0, 4)} ${d.slice(11, 16)}`
}

async function groundedNews(cfg, fx) {
  const prompt = `Sen bir futbol veri muhabirisin. ${kickoffText(fx)} (İstanbul saati) tarihinde oynanacak ${fx.league.country} ${fx.league.name} maçı **${fx.home.name} - ${fx.away.name}** için Google araması yap.
Bugünün tarihi: ${todayKey()}. Yalnızca SON 48 SAATTE yayımlanmış haberleri dikkate al:
- Sakat ve cezalı oyuncular (isim, pozisyon, ilk 11 oyuncusu mu)
- Muhtemel ilk 11, kadro dışı kalanlar, rotasyon
- Teknik direktör açıklamaları veya teknik direktör değişikliği
- Motivasyon / yorgunluk (Avrupa kupası, derbi, fikstür yoğunluğu)
Yanıtı Türkçe ve madde madde ver. Her madde: [Takım] Bilgi — Etki: yüksek/orta/düşük. Doğrulanamayan söylentileri 'söylenti' olarak işaretle. Kritik haber yoksa 'Kritik haber bulunamadı' yaz.`
  const { data, text } = await gemini(cfg, {
    contents: [{ role: 'user', parts: [{ text: prompt }] }],
    tools: [{ google_search: {} }],
    generationConfig: { temperature: 0.2, thinkingConfig: { thinkingBudget: 512 } },
  }, 22000)
  const meta = data.candidates[0].groundingMetadata || {}
  const seen = new Set(); const sources = []
  for (const ch of meta.groundingChunks || []) {
    const w = ch.web || {}
    if (w.uri && !seen.has(w.uri)) { seen.add(w.uri); sources.push({ title: w.title || w.uri, uri: w.uri }) }
  }
  return { text, sources: sources.slice(0, 8), queries: meta.webSearchQueries || [] }
}

function candLine(c, inBand) {
  const s = c.support
  return `- "${c.label}" | oran ${c.odds.toFixed(2)} (${c.odds_source}) | model %${(c.p * 100).toFixed(1)} | value ${c.edge >= 0 ? '+' : ''}${(c.edge * 100).toFixed(1)}% | form desteği ${s.form_hits}/${s.form_n}, H2H ${s.h2h_hits}/${s.h2h_n} | mod bandında: ${inBand ? 'evet' : 'hayır'}`
}

function analysisPrompt(fx, mode, model, selection, stats, news) {
  const ranked = selection.ranked
  const band = new Set(ranked.filter((c) => !c.outside_band).map((c) => c.key))
  const top = new Set(ranked.slice(0, 8).map((c) => c.key))
  const shown = [...ranked.slice(0, 8), ...model.candidates.filter((c) => ['1', 'X', '2', 'O2.5', 'BTTS_Y'].includes(c.key) && !top.has(c.key))]
  const p = model.probs
  const inj = (stats.injuries || []).map((a) => `- ${formatAbsence(a)}`).join('\n') || "- API'de kayıtlı sakatlık yok"
  const rules = mode === 'balanced'
    ? 'Hedef oran 1.45–1.85 (esnek tavan 1.95). Model olasılığı %62+ olan, düşük varyanslı ve istatistikle güçlü desteklenen tahmin seç. 1.20 altı anlamsız oranlardan kaçın.'
    : 'Hedef oran 2.30–4.50. Rastgele sürpriz değil; Model Olasılığı × Oran > 1.05 (pozitif value) şartını sağlayan, istatistik/haberle desteklenen kombo veya sürpriz seçenek seç.'
  return `Sen kıdemli bir spor veri analistisin. Matematiksel model, piyasa oranları ve güncel haberleri sentezleyerek risk moduna uygun TEK ana tahmin ve 2 alternatif belirle.

MAÇ: ${fx.league.country} ${fx.league.name} — ${fx.home.name} vs ${fx.away.name} (${kickoffText(fx)})
RİSK MODU: ${MODES[mode].label} — ${rules}

POISSON MODELİ (sezon %40 + son 5 iç/dış saha formu %60):
- λ ev = ${model.lambda_home.toFixed(2)}, λ deplasman = ${model.lambda_away.toFixed(2)}, sezon/form tutarlılığı = %${Math.round(model.xg.consistency * 100)}
- MS1 %${(p['1'] * 100).toFixed(1)} | X %${(p.X * 100).toFixed(1)} | MS2 %${(p['2'] * 100).toFixed(1)} | 1.5 Üst %${(p['O1.5'] * 100).toFixed(1)} | 2.5 Üst %${(p['O2.5'] * 100).toFixed(1)} | KG Var %${(p.BTTS_Y * 100).toFixed(1)}
- Form: ${stats.home.team.name} ${stats.home.form_string || '-'} | ${stats.away.team.name} ${stats.away.form_string || '-'} (W=G, D=B, L=M; en yeni solda)

ADAY TAHMİNLER (yalnızca bunlardan seç, etiketi AYNEN yaz):
${shown.map((c) => candLine(c, band.has(c.key))).join('\n')}

API SAKATLIK/CEZA LİSTESİ:
${inj}

GÜNCEL HABERLER (Google araması, son 48 saat):
${news?.text || 'Haber araması yapılamadı.'}

KURALLAR:
1. primary_pick ve alternatives[].pick yalnızca aday listesindeki etiketlerden biri olmalı; primary_pick "mod bandında: evet" olan bir aday olmalı.
2. Kritik eksikler tahmini olumsuz etkiliyorsa adjusted_probability'yi düşür (model olasılığından en fazla 15 puan sapma) ve güven skorunu revize et; gerekirse başka bir adaya geç.
3. confidence_score 1.0–10.0 arası olmalı. Asla "%100", "kesin", "garanti" gibi ifadeler kullanma.
4. value_edge_percent = (adjusted_probability × odds − 1) × 100. odds alanına aday listesindeki oranı yaz.
5. reasoning_bullets: 3–5 madde, somut sayılarla (λ, olasılık, form, H2H, haber).
6. key_absences: sakat/cezalı ve kritik kadro notları ("Takım: Oyuncu — durum"). Yoksa boş liste.
7. risk_warnings: tahmini bozabilecek 2–5 risk faktörü.
8. alternatives: tam 2 adet, ana tahminden farklı.
9. news_summary: haberlerden 2–5 maddelik kısa özet.
Tüm metinler Türkçe olmalı.`
}

async function structuredAnalysis(cfg, prompt) {
  const { text } = await gemini(cfg, {
    contents: [{ role: 'user', parts: [{ text: prompt }] }],
    generationConfig: { temperature: 0.3, responseMimeType: 'application/json', responseSchema: ANALYSIS_SCHEMA, thinkingConfig: { thinkingBudget: 1024 } },
  }, 28000)
  try {
    return JSON.parse(text.replace(/^```(json)?|```$/g, '').trim())
  } catch {
    throw new ProviderError(`Gemini JSON çözümlenemedi: ${text.slice(0, 120)}`)
  }
}

const normLabel = (s) => fold(s || '').replace(/"/g, '').split(/\s+/).filter(Boolean).join(' ')
const clampNum = (x, lo, hi, d) => (Number.isFinite(Number(x)) ? Math.max(lo, Math.min(hi, Number(x))) : d)

/** AI çıktısını doğrular: aday dışı/band dışı seçim reddedilir, oranı motor belirler, olasılık sınırlanır. */
export function postprocessGemini(g, mode, model, selection, stats, ruleBased) {
  const byLabel = new Map(model.candidates.map((c) => [normLabel(c.label), c]))
  const band = new Set(selection.ranked.filter((c) => !c.outside_band).map((c) => c.key))
  const pick = byLabel.get(normLabel(g.primary_pick))
  if (!pick) throw new Error('AI ana tahmini aday listesinde değil')
  if (band.size && !band.has(pick.key)) throw new Error('AI ana tahmini risk modu bandının dışında')
  const cons = model.xg.consistency
  const adjP = clampNum(g.adjusted_probability, Math.max(0.01, pick.p - 0.15), Math.min(0.99, pick.p + 0.1), pick.p)
  const engineConf = confidence(mode, { ...pick, p: adjP, edge: adjP * pick.odds - 1 }, cons)
  const used = new Set([pick.key]); const alts = []
  for (const a of g.alternatives || []) {
    const c = byLabel.get(normLabel(a.pick))
    if (!c || used.has(c.key)) continue
    used.add(c.key)
    alts.push({ pick: c.label, odds: c.odds, confidence_score: clampNum(a.confidence_score, 1, 9.5, confidence(mode, c, cons)), short_reason: sanitize(a.short_reason || altEntry({ ...c, confidence_score: 5 }).short_reason) })
    if (alts.length === 2) break
  }
  for (const c of selection.ranked) { if (alts.length === 2) break; if (!used.has(c.key)) { used.add(c.key); alts.push(altEntry(c)) } }
  const bullets = (g.reasoning_bullets || []).map(String).filter((b) => b.trim()).map(sanitize).slice(0, 5)
  for (const b of ruleBased.reasoning_bullets) { if (bullets.length >= 3) break; bullets.push(b) }
  let absences = (g.key_absences || []).map(String).filter((x) => x.trim()).map(sanitize).slice(0, 8)
  if (!absences.length) absences = (stats.injuries || []).map(formatAbsence).slice(0, 8)
  let warnings = [...new Set([...selection.notes, ...(g.risk_warnings || []).map(String).filter((x) => x.trim()).map(sanitize)])]
  if (pick.odds_source === 'estimated') warnings.push('Bu seçenek için piyasada oran bulunamadı; oran modelden tahmin edildi.')
  if (!warnings.length) warnings = ruleBased.risk_warnings
  return {
    analysis: {
      primary_pick: pick.label, market: sanitize(g.market || marketName(pick)), odds: pick.odds,
      confidence_score: round(clampNum(g.confidence_score, 1, 9.5, engineConf), 1),
      risk_level: ['Düşük', 'Orta', 'Yüksek'].includes(g.risk_level) ? g.risk_level : riskLevel(adjP),
      value_edge_percent: round((adjP * pick.odds - 1) * 100, 1),
      reasoning_bullets: bullets, key_absences: absences, risk_warnings: warnings.slice(0, 6), alternatives: alts,
    },
    adjustedProbability: round(adjP, 4),
    newsSummary: (g.news_summary || []).map(String).map(sanitize).slice(0, 5),
  }
}

// ---- Veri katmanı (önbellek kuralları) --------------------------------------
const nextMidnightMs = () => Date.parse(`${addDays(todayKey(), 1)}T00:00:00+03:00`)

export async function leagueFixtures(cfg, lg) {
  const today = todayKey()
  const key = `${prefix}/fixtures/${lg.id}/${today}`
  const meta = { league_id: lg.id, error: null, stale: false }
  let hit = await cacheGet(key)
  if (!hit) {
    try {
      const data = await fetchFixtures(cfg, lg, today, addDays(today, 6))
      hit = await cachePut(key, data, { expiresAt: nextMidnightMs() }) // lig başına günde en fazla 1 çekim
    } catch (e) {
      meta.error = e.message
      hit = await cacheGet(`${prefix}/fixtures/${lg.id}/${addDays(today, -1)}`, { allowStale: true })
      if (!hit) return [[], meta]
      meta.stale = true
    }
  }
  const now = Date.now()
  const fixtures = hit.data.map((f) => (f.status === 'NS' && Date.parse(f.kickoff) <= now ? { ...f, status_label: 'Başladı' } : f))
  return [fixtures, meta]
}

async function leagueOdds(cfg, lg, fixtures, force = false, cacheOnly = false) {
  const key = `${prefix}/odds/${lg.id}`
  const hit = await cacheGet(key)
  if (hit) return hit.data
  if (cacheOnly) {
    // Kota koruma: liste ekranı oran çekmez, yalnızca önbellekteki (gerekirse eski) oranları gösterir
    const stale = await cacheGet(key, { allowStale: true })
    return stale ? stale.data : {}
  }
  if (!cfg.keys.odds) return {}
  const now = Date.now()
  const matchday = fixtures.some((f) => f.status === 'NS' && Date.parse(f.kickoff) >= now && Date.parse(f.kickoff) <= now + MATCHDAY_WINDOW)
  if (!force && !matchday) {
    const stale = await cacheGet(key, { allowStale: true })
    return stale ? stale.data : {}
  }
  let events
  try {
    events = await fetchOddsEvents(cfg, lg)
  } catch {
    const stale = await cacheGet(key, { allowStale: true })
    return stale ? stale.data : {}
  }
  const data = {}
  for (const f of fixtures) {
    const ev = matchOddsEvent(f, events)
    if (ev && Object.keys(ev.base).length) data[f.id] = { base: ev.base, bookmakers: ev.bookmakers, source: 'market', matched: `${ev.home_team} - ${ev.away_team}` }
  }
  await cachePut(key, data, { ttlMs: ODDS_TTL })
  return data
}

const analysisKey = (id, mode) => `${prefix}/analysis/${id}/${mode}`

export async function fixturesList(cfg) {
  const results = await Promise.all(LEAGUES.map((lg) => leagueFixtures(cfg, lg)))
  const all = []; const errors = []
  const oddsByLeague = await Promise.all(results.map(([fx], i) => leagueOdds(cfg, LEAGUES[i], fx, false, true)))
  results.forEach(([fx, meta], i) => {
    if (meta.error) errors.push({ league_id: meta.league_id, league: LEAGUES[i].name, error: meta.error, stale: meta.stale })
    for (const f of fx) {
      const base = oddsByLeague[i][f.id]?.base
      all.push({ ...f, preview_odds: base ? { 1: base['1'] ?? null, X: base.X ?? null, 2: base['2'] ?? null } : null })
    }
  })
  const keys = all.flatMap((f) => Object.keys(MODES).map((m) => analysisKey(f.id, m)))
  const have = await cacheHas(keys)
  for (const f of all) f.analysis_status = Object.fromEntries(Object.keys(MODES).map((m) => [m, have.has(analysisKey(f.id, m))]))
  all.sort((a, b) => a.timestamp - b.timestamp || a.league_id - b.league_id || a.id - b.id)
  return { count: all.length, range: 'week', fixtures: all, errors }
}

export class NotFound extends Error {}

export async function analyze(cfg, id, mode, refresh = false) {
  if (!MODES[mode]) throw new Error(`Geçersiz risk modu: ${mode}`)
  const key = analysisKey(id, mode)
  if (!refresh) {
    const hit = await cacheGet(key)
    if (hit) return { ...hit.data, meta: { ...hit.data.meta, cached: true } }
  }
  let fx = null; let lg = null
  for (const l of LEAGUES) {
    const [list] = await leagueFixtures(cfg, l)
    fx = list.find((f) => f.id === id)
    if (fx) { lg = LEAGUES_BY_ID[l.id]; break }
  }
  if (!fx) throw new NotFound(`Maç bulunamadı: ${id}`)
  const warnings = []

  const statsKey = `${prefix}/stats/${id}`
  let stats = (await cacheGet(statsKey))?.data
  if (!stats) {
    try {
      stats = await fetchStats(cfg, lg, fx)
      await cachePut(statsKey, stats, { ttlMs: STATS_TTL }) // lazy-load, 6 saat
    } catch (e) {
      const stale = await cacheGet(statsKey, { allowStale: true })
      if (!stale) throw e
      stats = stale.data
      warnings.push('İstatistik servisi yanıt vermedi; son önbellek verisi kullanıldı.')
    }
  }
  for (const w of stats.warnings || []) warnings.push(`Kısmi istatistik: ${w}`)

  const [leagueFx] = await leagueFixtures(cfg, lg)
  const odds = (await leagueOdds(cfg, lg, leagueFx, true))[id]
  const base = odds?.base

  const model = runModel(lg, stats, base)
  const selection = select(mode, model.candidates, model.xg.consistency)
  const absences = stats.injuries || []
  const buildRuleBased = (extra = []) => {
    const pick = selection.ranked[0]
    return {
      primary_pick: pick.label, market: marketName(pick), odds: pick.odds, confidence_score: pick.confidence_score,
      risk_level: pick.risk_level, value_edge_percent: round(pick.edge * 100, 1),
      reasoning_bullets: reasoning(fx, pick, model, model, stats, false),
      key_absences: absences.map(formatAbsence).slice(0, 8),
      risk_warnings: riskWarnings(fx, mode, pick, model, stats, absences, [...selection.notes, ...extra]),
      alternatives: selection.ranked.slice(1, 3).map(altEntry),
    }
  }
  if (!base) warnings.push(cfg.keys.odds ? 'Bu maç için piyasa oranı bulunamadı; oranlar modelden tahmin edildi.' : 'The Odds API anahtarı yok; oranlar modelden tahmin edildi.')

  let analysis = buildRuleBased(warnings)
  let news = { provider: 'none', summary: absences.map(formatAbsence), sources: [], queries: [] }
  let aiEngine = 'rule-based'
  let adjP = null
  if (cfg.keys.gemini) {
    let grounded = null
    try {
      grounded = await groundedNews(cfg, fx)
      news = { provider: 'gemini', summary: [], sources: grounded.sources, queries: grounded.queries, raw: grounded.text }
    } catch (e) {
      warnings.push('Canlı haber araması başarısız oldu; yalnızca API sakatlık verisi kullanıldı.')
    }
    try {
      const g = await structuredAnalysis(cfg, analysisPrompt(fx, mode, model, selection, stats, grounded))
      const out = postprocessGemini(g, mode, model, selection, stats, analysis)
      analysis = out.analysis
      adjP = out.adjustedProbability
      news.summary = out.newsSummary.length ? out.newsSummary : news.summary
      aiEngine = cfg.geminiModel
    } catch (e) {
      analysis = buildRuleBased([...warnings, `AI sentezi kullanılamadı (${String(e.message).slice(0, 80)}); matematiksel motor tercihi gösteriliyor.`])
    }
  } else {
    analysis.risk_warnings = ['Gemini API anahtarı tanımlı değil; canlı haber kontrolü yapılmadı.', ...analysis.risk_warnings].slice(0, 6)
  }

  const band = new Set(selection.ranked.filter((c) => !c.outside_band).map((c) => c.key))
  const primary = pickMeta(analysis.primary_pick, model)
  if (primary && adjP != null) primary.p_final = adjP
  const result = {
    match: fx,
    mode: { key: mode, label: MODES[mode].label, description: MODES[mode].description },
    analysis,
    picks: { primary, alternatives: analysis.alternatives.map((a) => pickMeta(a.pick, model)).filter(Boolean) },
    model: {
      lambda_home: model.lambda_home, lambda_away: model.lambda_away, base_lambda_home: model.lambda_home, base_lambda_away: model.lambda_away,
      multipliers: model.multipliers, consistency: model.xg.consistency, weights: model.xg.weights, league_avg: model.xg.league_avg,
      breakdown: model.xg.breakdown,
      probabilities: Object.fromEntries(MAIN_KEYS.map((k) => [k, model.probs[k]])),
      base_probabilities: Object.fromEntries(MAIN_KEYS.map((k) => [k, model.probs[k]])),
      top_scores: model.top_scores, matrix: model.display_matrix,
    },
    markets: marketRows(model.candidates, band),
    odds: { available: Boolean(base), bookmakers: odds?.bookmakers || 0, source: odds?.source || 'estimated' },
    stats: { home: stats.home, away: stats.away, h2h: stats.h2h },
    news,
    meta: { source: 'live', ai_engine: aiEngine, cached: false, fallback: selection.fallback, generated_at: new Date().toISOString(), warnings },
  }
  await cachePut(key, result, { ttlMs: ANALYSIS_TTL })
  return result
}

export { absenceMultipliers }
