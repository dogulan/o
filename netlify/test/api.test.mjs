// Netlify fonksiyonunun uçtan uca testi: demo → PIN → anahtar → canlı mod (sahte dış API'lerle).
// Çalıştırma: node netlify/test/run.mjs
import assert from 'node:assert/strict'
import handler from '../functions/api.mjs'

const base = 'https://site.test'
let pin = ''
const call = async (path, { method = 'GET', body } = {}) => {
  const headers = { 'content-type': 'application/json' }
  if (pin) headers['x-app-pin'] = pin
  const res = await handler(new Request(base + path, { method, headers, body: body ? JSON.stringify(body) : undefined }))
  return { status: res.status, data: await res.json() }
}

// ---- Sahte dış API'ler ------------------------------------------------------
const counts = { football: 0, odds: 0, gemini: 0 }
const istanbulDay = (n) => new Date(Date.now() + 3 * 36e5 + n * 864e5).toISOString().slice(0, 10)
const kickoffUtc = `${istanbulDay(1)}T17:00:00+00:00`
const realFetch = globalThis.fetch
let geminiFail = false
globalThis.fetch = async (url, init = {}) => {
  const u = new URL(url)
  const q = Object.fromEntries(u.searchParams)
  const ok = (d, headers = {}) => new Response(JSON.stringify(d), { status: 200, headers: { 'content-type': 'application/json', ...headers } })
  if (u.host === 'v3.football.api-sports.io') {
    counts.football++
    assert.equal(init.headers['x-apisports-key'], 'FOOTBALL-KEY-1234')
    if (u.pathname === '/fixtures' && q.league) {
      if (q.league !== '39') return ok({ errors: [], response: [] })
      return ok({ errors: [], response: [{
        fixture: { id: 555, date: kickoffUtc, status: { short: 'NS', elapsed: null }, venue: { name: 'Emirates' } },
        league: { round: 'Regular Season - 14' },
        teams: { home: { id: 42, name: 'Arsenal', logo: null }, away: { id: 49, name: 'Chelsea', logo: null } },
        goals: { home: null, away: null } }] }, { 'x-ratelimit-requests-remaining': '95' })
    }
    if (u.pathname === '/fixtures' && q.team) {
      const tid = Number(q.team)
      return ok({ errors: [], response: Array.from({ length: 12 }, (_, i) => {
        const home = i % 2 === 0; const gf = tid === 42 ? 2 : 1
        return { fixture: { id: i, date: `${istanbulDay(-7 * (i + 1))}T18:00:00+00:00`, status: { short: 'FT' } },
          league: { id: 39, name: 'Premier League' },
          teams: home ? { home: { id: tid, name: 'T' }, away: { id: 999, name: `Opp${i}` } } : { home: { id: 999, name: `Opp${i}` }, away: { id: tid, name: 'T' } },
          goals: home ? { home: gf, away: 1 } : { home: 1, away: gf } }
      }) })
    }
    if (u.pathname === '/teams/statistics') {
      const s = q.team === '42'
      return ok({ errors: [], response: { form: 'WWDWL', fixtures: { played: { home: 7, away: 7 } },
        goals: { for: { average: { home: s ? '2.1' : '1.4', away: s ? '1.6' : '1.1' } }, against: { average: { home: s ? '0.7' : '1.1', away: s ? '1.0' : '1.5' } } } } })
    }
    if (u.pathname === '/fixtures/headtohead') return ok({ errors: [], response: [{ fixture: { date: '2025-03-01T15:00:00+00:00' }, teams: { home: { name: 'Arsenal' }, away: { name: 'Chelsea' } }, goals: { home: 2, away: 1 } }] })
    if (u.pathname === '/injuries') return ok({ errors: [], response: [{ player: { name: 'B. Saka', type: 'Missing Fixture', reason: 'Hamstring Injury' }, team: { id: 42, name: 'Arsenal' } }] })
  }
  if (u.host === 'api.the-odds-api.com') {
    counts.odds++
    if (!u.pathname.includes('soccer_epl')) return ok([])
    const books = [0, 1, 2].map((i) => ({ key: `b${i}`, markets: [
      { key: 'h2h', outcomes: [{ name: 'Arsenal FC', price: 1.8 + i * 0.02 }, { name: 'Chelsea FC', price: 4.4 }, { name: 'Draw', price: 3.8 }] },
      { key: 'totals', outcomes: [{ name: 'Over', price: 1.85, point: 2.5 }, { name: 'Under', price: 1.95, point: 2.5 }] }] }))
    return ok([{ home_team: 'Arsenal FC', away_team: 'Chelsea FC', commence_time: kickoffUtc.replace('+00:00', 'Z'), bookmakers: books }], { 'x-requests-remaining': '480' })
  }
  if (u.host === 'generativelanguage.googleapis.com') {
    counts.gemini++
    if (geminiFail) return new Response('{"error":"boom"}', { status: 500 })
    const body = JSON.parse(init.body)
    if (body.tools) return ok({ candidates: [{ content: { parts: [{ text: '[Arsenal] Saka sakat — Etki: yüksek' }] }, groundingMetadata: { webSearchQueries: ['Arsenal Chelsea'], groundingChunks: [{ web: { uri: 'https://example.com/n', title: 'Haber' } }] } }] })
    const prompt = body.contents[0].parts[0].text
    const inBand = [...prompt.matchAll(/- "([^"]+)" \|.*mod bandında: evet/g)].map((m) => m[1])
    const all = [...prompt.matchAll(/- "([^"]+)" \|/g)].map((m) => m[1]).filter((x) => x !== inBand[0])
    const out = { primary_pick: inBand[0], market: 'Test', odds: 9.99, confidence_score: 14, risk_level: 'Düşük', value_edge_percent: 50,
      reasoning_bullets: ['Bu %100 kesin bir tercih.', 'Arsenal iç sahada güçlü.', 'Chelsea deplasmanda zayıf.'],
      key_absences: ['Arsenal: B. Saka — Sakat'], risk_warnings: ['Derbi atmosferi.'],
      alternatives: all.slice(0, 2).map((p) => ({ pick: p, odds: 1, confidence_score: 6, short_reason: 'Test' })),
      adjusted_probability: 0.99, news_summary: ['Saka sakat.'] }
    return ok({ candidates: [{ content: { parts: [{ text: JSON.stringify(out) }] } }] })
  }
  return realFetch(url, init)
}

// ---- Senaryo -----------------------------------------------------------------
let r = await call('/api/status')
assert.equal(r.data.mode, 'demo'); assert.equal(r.data.needs_setup, true)
assert.equal((await call('/api/fixtures')).status, 401, 'PIN olmadan veri yok')
assert.equal((await call('/api/setup', { method: 'POST', body: { pin: '12' } })).status, 400, 'kısa PIN reddedilir')
assert.equal((await call('/api/setup', { method: 'POST', body: { pin: '4821' } })).status, 200)
assert.equal((await call('/api/setup', { method: 'POST', body: { pin: '9999' } })).status, 409, 'PIN ikinci kez kurulamaz')
pin = '0000'
assert.equal((await call('/api/fixtures')).status, 401, 'yanlış PIN')
pin = '4821'
r = await call('/api/fixtures')
assert.equal(r.status, 200); assert.ok(r.data.count > 40, 'demo fikstürler')
const demoId = r.data.fixtures[0].id
r = await call(`/api/matches/${demoId}/analysis?mode=balanced`)
assert.equal(r.data.meta.source, 'demo')
console.log('✓ demo + PIN akışı')

r = await call('/api/settings', { method: 'POST', body: { football: 'FOOTBALL-KEY-1234', odds: 'ODDS-KEY-5678', gemini: 'GEMINI-KEY-9012' } })
assert.equal(r.status, 200)
assert.equal(r.data.keys.football.masked, '••••1234')
assert.ok(!JSON.stringify(r.data).includes('FOOTBALL-KEY'), 'anahtar geri sızmaz')
r = await call('/api/status')
assert.equal(r.data.mode, 'live'); assert.equal(r.data.services.ai, 'gemini-2.5-flash')

r = await call('/api/fixtures')
assert.equal(r.data.count, 1); assert.equal(r.data.fixtures[0].home.name, 'Arsenal')
assert.equal(r.data.fixtures[0].preview_odds, null, 'liste oran çekmez (kota koruma)')
assert.equal(counts.odds, 0)
const fb = counts.football
await call('/api/fixtures')
assert.equal(counts.football, fb, 'fikstür günde 1 kez')
console.log('✓ canlı fikstür + önbellek')

r = await call('/api/matches/555/analysis?mode=balanced')
assert.equal(r.status, 200, JSON.stringify(r.data))
const a = r.data
assert.equal(a.meta.ai_engine, 'gemini-2.5-flash')
assert.notEqual(a.analysis.odds, 9.99, 'oranı motor belirler')
assert.ok(a.analysis.confidence_score <= 9.5)
assert.ok(!a.analysis.reasoning_bullets.join(' ').includes('%100'))
assert.ok(a.picks.primary.p_final <= a.picks.primary.p_model + 0.1 + 1e-9)
assert.equal(a.analysis.alternatives.length, 2)
assert.equal(a.news.sources[0].uri, 'https://example.com/n')
assert.equal(a.odds.available, true); assert.equal(counts.odds, 1)
assert.deepEqual(Object.keys(a.analysis).sort(), ['alternatives', 'confidence_score', 'key_absences', 'market', 'odds', 'primary_pick', 'reasoning_bullets', 'risk_level', 'risk_warnings', 'value_edge_percent'])
console.log('✓ canlı analiz + Gemini doğrulaması')

const fb2 = counts.football
r = await call('/api/matches/555/analysis?mode=high_odds')
assert.equal(counts.football, fb2, 'istatistik 6 saat önbellekte'); assert.equal(counts.odds, 1, 'oran 6 saat önbellekte')
r = await call('/api/matches/555/analysis?mode=balanced')
assert.equal(r.data.meta.cached, true)
r = await call('/api/fixtures')
assert.ok(r.data.fixtures[0].preview_odds['1'] > 1.8, 'analizden sonra liste önbellek oranını gösterir')
assert.deepEqual(r.data.fixtures[0].analysis_status, { balanced: true, high_odds: true })

geminiFail = true
r = await call('/api/matches/555/analysis?mode=balanced&refresh=true')
geminiFail = false
assert.equal(r.data.meta.ai_engine, 'rule-based')
assert.ok(r.data.analysis.key_absences.some((x) => x.includes('Saka')))
console.log('✓ Gemini hatasında kural tabanlı yedek')

r = await call('/api/settings', { method: 'POST', body: { new_pin: '777777' } })
assert.equal(r.status, 200)
assert.equal((await call('/api/fixtures')).status, 401, 'eski PIN artık geçersiz')
pin = '777777'
assert.equal((await call('/api/fixtures')).status, 200)
assert.equal((await call('/api/matches/1/analysis')).status, 404)
console.log('✓ PIN değiştirme + 404')
console.log('TÜM TESTLER GEÇTİ')
