// backend/app/services/mock.py'nin tarayıcı karşılığı: deterministik demo fikstür, istatistik, kadro ve oran.
// Takım adları gerçektir; skorlar, eksikler ve haberler tamamen ÖRNEK veridir.
import { BASE, BASE_KEYS, absenceMultipliers, expectedGoals, prob, round, scoreMatrix } from './engine'
import LEAGUES from './leagues.json'

export { LEAGUES }
export const LEAGUES_BY_ID = Object.fromEntries(LEAGUES.map((l) => [l.id, l]))
export const TZ_OFFSET_H = 3 // Europe/Istanbul (UTC+3, yaz saati yok)

// ---- Tohumlu rastgele sayı üreteci ----------------------------------------
function hash(str) {
  let h1 = 0xdeadbeef
  let h2 = 0x41c6ce57
  for (let i = 0; i < str.length; i++) {
    const ch = str.charCodeAt(i)
    h1 = Math.imul(h1 ^ ch, 2654435761)
    h2 = Math.imul(h2 ^ ch, 1597334677)
  }
  h1 = Math.imul(h1 ^ (h1 >>> 16), 2246822507) ^ Math.imul(h2 ^ (h2 >>> 13), 3266489909)
  return h1 >>> 0
}

function rng(...parts) {
  let s = hash(parts.join('|'))
  const random = () => {
    s = (s + 0x6d2b79f5) | 0
    let t = Math.imul(s ^ (s >>> 15), 1 | s)
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296
  }
  return {
    random,
    gauss: (mu, sigma) => mu + sigma * Math.sqrt(-2 * Math.log(1 - random())) * Math.cos(2 * Math.PI * random()),
    choice: (arr) => arr[Math.floor(random() * arr.length)],
    randint: (a, b) => a + Math.floor(random() * (b - a + 1)),
    shuffle: (arr) => {
      for (let i = arr.length - 1; i > 0; i--) {
        const j = Math.floor(random() * (i + 1))
        ;[arr[i], arr[j]] = [arr[j], arr[i]]
      }
      return arr
    },
    sample(arr, n) {
      return this.shuffle([...arr]).slice(0, n)
    },
  }
}

function poissonDraw(r, lam) {
  const limit = Math.exp(-lam)
  let k = 0
  let p = 1
  for (;;) {
    p *= r.random()
    if (p <= limit) return k
    k++
  }
}

// ---- Tarih yardımcıları (YYYY-MM-DD anahtarları) ---------------------------
const toUTC = (key) => {
  const [y, m, d] = key.split('-').map(Number)
  return Date.UTC(y, m - 1, d)
}
export const addDays = (key, n) => new Date(toUTC(key) + n * 864e5).toISOString().slice(0, 10)
const weekday = (key) => (new Date(toUTC(key)).getUTCDay() + 6) % 7 // Pazartesi=0
const daysBetween = (a, b) => Math.round((toUTC(b) - toUTC(a)) / 864e5)
export const todayKey = () => new Date(Date.now() + TZ_OFFSET_H * 36e5).toISOString().slice(0, 10)

function isoWeek(key) {
  const d = new Date(toUTC(key))
  const day = (d.getUTCDay() + 6) % 7
  d.setUTCDate(d.getUTCDate() - day + 3)
  const year = d.getUTCFullYear()
  const firstThu = new Date(Date.UTC(year, 0, 4))
  const week = 1 + Math.round(((d - firstThu) / 864e5 - 3 + ((firstThu.getUTCDay() + 6) % 7)) / 7)
  return [year, week]
}

function seasonStart(key) {
  const [y, m, d] = key.split('-').map(Number)
  const year = m > 8 || (m === 8 && d >= 15) ? y : y - 1
  return `${year}-08-15`
}

// ---- Takımlar --------------------------------------------------------------
const att = (r) => 0.65 + ((r - 50) / 40) * 0.75
const def = (r) => 1.35 - ((r - 50) / 40) * 0.7
const trueLambdas = (lg, rh, ra) => [lg.avg_home * att(rh) * def(ra), lg.avg_away * att(ra) * def(rh)]

function team(lg, idx) {
  const [name, rating] = lg.teams[idx]
  return { id: lg.id * 1000 + idx, name, logo: null, rating }
}
const teamById = (lg, id) => team(lg, id - lg.id * 1000)
const pub = (lg) => ({ id: lg.id, code: lg.code, name: lg.name, country: lg.country })
const plainTeam = (t) => ({ id: t.id, name: t.name, logo: t.logo })

// ---- Fikstür ---------------------------------------------------------------
function roundForWeek(lg, monday) {
  const idx = LEAGUES.findIndex((l) => l.id === lg.id)
  const [isoYear, wk] = isoWeek(monday)
  const r = rng('round', lg.id, monday)
  const order = r.shuffle(lg.teams.map((_, i) => i))
  const start = (idx * 3 + wk) % 7
  const roundNo = Math.max(1, Math.floor(daysBetween(seasonStart(monday), monday) / 7) + 1)
  const out = []
  for (let j = 0; j + 1 < order.length; j += 2) {
    const h = team(lg, order[j])
    const a = team(lg, order[j + 1])
    const day = addDays(monday, start + r.choice([0, 1, 1, 2]))
    const slot = r.choice(lg.slots)
    const kickoff = `${day}T${slot}:00+03:00`
    out.push({
      id: lg.id * 10_000_000 + (isoYear % 100) * 100_000 + wk * 1000 + j / 2,
      league_id: lg.id,
      league: pub(lg),
      round: `${roundNo}. Hafta`,
      kickoff,
      timestamp: Date.parse(kickoff) / 1000,
      status: 'NS', status_label: 'Başlamadı', minute: null,
      venue: `${h.name} Stadyumu`,
      home: plainTeam(h), away: plainTeam(a),
      score: { home: null, away: null },
    })
  }
  return out
}

export function applyStatus(fx, nowMs = Date.now()) {
  const lg = LEAGUES_BY_ID[fx.league_id]
  const elapsed = (nowMs - Date.parse(fx.kickoff)) / 60000
  if (elapsed < 0) return { ...fx, status: 'NS', status_label: 'Başlamadı', minute: null, score: { home: null, away: null } }
  const h = teamById(lg, fx.home.id)
  const a = teamById(lg, fx.away.id)
  const [lh, la] = trueLambdas(lg, h.rating, a.rating)
  const r = rng('score', fx.id)
  const final = [poissonDraw(r, lh), poissonDraw(r, la)]
  if (elapsed >= 110) return { ...fx, status: 'FT', status_label: 'Bitti', minute: 90, score: { home: final[0], away: final[1] } }
  const minute = Math.floor(Math.min(90, elapsed < 47 ? elapsed : Math.max(46, elapsed - 17)))
  const frac = minute / 90
  return { ...fx, status: 'LIVE', status_label: 'Canlı', minute, score: { home: Math.floor(final[0] * frac), away: Math.floor(final[1] * frac) } }
}

export function leagueFixtures(lg, start, days = 7) {
  const monday = addDays(start, -weekday(start))
  let fixtures = []
  const weeks = Math.floor((days + weekday(start)) / 7) + 1
  for (let w = 0; w < weeks; w++) fixtures = fixtures.concat(roundForWeek(lg, addDays(monday, 7 * w)))
  const end = addDays(start, days)
  return fixtures
    .filter((f) => f.kickoff.slice(0, 10) >= start && f.kickoff.slice(0, 10) < end)
    .sort((x, y) => x.timestamp - y.timestamp || x.id - y.id)
}

// ---- İstatistik ------------------------------------------------------------
const result = (gf, ga) => (gf > ga ? 'W' : gf === ga ? 'D' : 'L')

function simulateHistory(lg, t, asOf, r) {
  const others = lg.teams.map((_, i) => i).filter((i) => lg.id * 1000 + i !== t.id)
  let venue = r.choice(['H', 'A'])
  let d = asOf
  const matches = []
  for (let k = 0; k < 10; k++) {
    d = addDays(d, -r.choice([6, 7, 7, 8]))
    const opp = team(lg, r.choice(others))
    let lf, la
    if (venue === 'H') [lf, la] = trueLambdas(lg, t.rating, opp.rating)
    else [la, lf] = trueLambdas(lg, opp.rating, t.rating)
    const noise = r.gauss(1, 0.1)
    const gf = poissonDraw(r, Math.max(0.1, lf * noise))
    const ga = poissonDraw(r, Math.max(0.1, la / noise))
    matches.push({ date: d, opponent: opp.name, venue, gf, ga, result: result(gf, ga), competition: lg.name })
    venue = venue === 'H' ? 'A' : 'H'
  }
  return matches
}

function teamStats(lg, teamId, asOf) {
  const t = teamById(lg, teamId)
  const monday = addDays(asOf, -weekday(asOf))
  const r = rng('stats', teamId, monday)
  const rounds = Math.max(3, Math.min(2 * (lg.teams.length - 1), Math.floor(daysBetween(seasonStart(asOf), asOf) / 7)))
  const ph = Math.floor(rounds / 2)
  const n = () => Math.max(0.5, r.gauss(1, 0.12))
  const season = {
    played_home: ph, played_away: rounds - ph,
    gf_home: round(lg.avg_home * att(t.rating) * n(), 2),
    ga_home: round(lg.avg_away * def(t.rating) * n(), 2),
    gf_away: round(lg.avg_away * att(t.rating) * n(), 2),
    ga_away: round(lg.avg_home * def(t.rating) * n(), 2),
  }
  const history = simulateHistory(lg, t, asOf, r)
  return {
    team: plainTeam(t), season, history, recent_form: history.slice(0, 5),
    form_string: history.slice(0, 5).map((m) => m.result).join(''),
  }
}

function h2h(lg, homeId, awayId, asOf) {
  const [aId, bId] = [homeId, awayId].sort((x, y) => x - y)
  const r = rng('h2h', aId, bId, seasonStart(asOf).slice(0, 4))
  const ta = teamById(lg, aId)
  const tb = teamById(lg, bId)
  let d = addDays(asOf, -r.randint(40, 120))
  const games = []
  for (let k = 0; k < 5; k++) {
    const [home, away] = k % 2 === 0 ? [ta, tb] : [tb, ta]
    const [lh, la] = trueLambdas(lg, home.rating, away.rating)
    games.push({ date: d, home: home.name, away: away.name, home_goals: poissonDraw(r, lh), away_goals: poissonDraw(r, la) })
    d = addDays(d, -r.randint(150, 220))
  }
  return games
}

const ABSENCE_POOL = [
  ['Golcü forvet (takımın gol lideri)', 'Sakat', 'Arka adale sakatlığı, maçta forma giymesi beklenmiyor', 'attack', 0.1],
  ['Kaptan / merkez orta saha', 'Cezalı', 'Sarı kart cezası nedeniyle forma giyemeyecek', 'both', 0.05],
  ['İlk 11 stoper', 'Sakat', 'Diz bağlarında zorlanma, 2-3 hafta sahalardan uzak', 'defence', 0.08],
  ['Kanat oyuncusu', 'Şüpheli', 'Ayak bileği problemi; son antrenmana göre karar verilecek', 'attack', 0.04],
  ['Birinci kaleci', 'Sakat', 'Parmak kırığı; yedek kaleci kalede olacak', 'defence', 0.07],
  ['Sol bek', 'Cezalı', 'Kırmızı kart cezalısı', 'defence', 0.03],
  ['Ofansif orta saha (asist lideri)', 'Sakat', 'Kas zorlanması, kadroya alınmadı', 'attack', 0.07],
  ['Defansif orta saha', 'Şüpheli', 'Grip nedeniyle antrenmana çıkmadı', 'defence', 0.03],
]

const NEWS_POOL = [
  ['{team} teknik direktörü basın toplantısında rotasyon sinyali verdi.', 'attack', 0.04],
  ['{team}, hafta içi oynadığı Avrupa kupası maçı sonrası yorgunluk riski taşıyor.', 'both', 0.03],
  ['{team} cephesinde son antrenman tam kadro yapıldı; sürpriz eksik yok.', null, 0],
  ['{team} yönetimi teknik direktöre güvenoyu verdi; takımda moral yüksek.', null, 0],
  ['{team} son 3 maçtır kalesini gole kapatamadı; savunmada değişiklik bekleniyor.', 'defence', 0.02],
  ['{team} yeni teknik direktörüyle ilk iç saha maçına çıkacak.', null, 0],
]

export function absencesAndNews(fx) {
  const r = rng('absences', fx.id)
  const absences = []
  for (const side of ['home', 'away']) {
    const n = r.choice([0, 0, 1, 1, 2, 3])
    for (const [player, status, detail, type, value] of r.sample(ABSENCE_POOL, n)) {
      absences.push({ team: fx[side].name, side, player, status, detail, impact: { type, value } })
    }
  }
  const news = []
  const count = r.choice([1, 2, 2])
  for (let i = 0; i < count; i++) {
    const side = r.choice(['home', 'away'])
    const [text, type, value] = r.choice(NEWS_POOL)
    const item = { side, text: text.replace('{team}', fx[side].name), impact: type ? { type, value } : null }
    if (!news.some((x) => x.text === item.text)) news.push(item)
  }
  return [absences, news]
}

function statsPair(lg, fx, asOf) {
  const home = teamStats(lg, fx.home.id, asOf)
  const away = teamStats(lg, fx.away.id, asOf)
  home.venue_form = home.history.filter((m) => m.venue === 'H').slice(0, 5)
  away.venue_form = away.history.filter((m) => m.venue === 'A').slice(0, 5)
  return [home, away]
}

export function statsBundle(lg, fx, asOf) {
  const [home, away] = statsPair(lg, fx, asOf)
  return { home, away, h2h: h2h(lg, fx.home.id, fx.away.id, asOf), injuries: absencesAndNews(fx)[0], source: 'demo' }
}

// ---- Oranlar ---------------------------------------------------------------
export function fixtureOdds(lg, fx, asOf) {
  const r = rng('odds', fx.id)
  const h = teamById(lg, fx.home.id)
  const a = teamById(lg, fx.away.id)
  const [th, ta] = trueLambdas(lg, h.rating, a.rating)
  const [home, away] = statsPair(lg, fx, asOf)
  const xg = expectedGoals(home, away, lg)
  const [abs, news] = absencesAndNews(fx)
  const mult = absenceMultipliers([...abs, ...news])
  const lh = (0.2 * th + 0.8 * xg.lambda_home) * mult.home ** 0.5 * r.gauss(1, 0.05)
  const la = (0.2 * ta + 0.8 * xg.lambda_away) * mult.away ** 0.5 * r.gauss(1, 0.05)
  const m = scoreMatrix(Math.max(0.2, lh), Math.max(0.2, la))
  const margin = 0.045 + r.random() * 0.03
  const base = {}
  for (const k of BASE_KEYS) {
    const p = prob(m, BASE[k].predicate)
    base[k] = round(Math.max(1.02, (1 / (p * (1 + margin))) * r.gauss(1, 0.025)), 2)
  }
  return { base, bookmakers: r.randint(6, 14), source: 'demo' }
}
