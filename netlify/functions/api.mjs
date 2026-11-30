// Netlify Function: /api/* uç noktaları (FastAPI backend'in sunucusuz karşılığı).
// Anahtar yoksa demo motoru, API-Football anahtarı varsa canlı mod çalışır.
import * as demo from '../../frontend/src/demo/api.js'
import { LEAGUES } from '../../frontend/src/demo/mock.js'
import { MODES } from '../../frontend/src/demo/engine.js'
import { NotFound, ProviderError, analyze, fixturesList } from '../lib/live.mjs'
import { checkPin, currentSeason, loadSettings, mask, setPin, updateKeys } from '../lib/settings.mjs'
import { quotaNotes } from '../lib/store.mjs'

const json = (data, status = 200) =>
  Response.json(data, { status, headers: { 'cache-control': 'no-store', 'x-content-type-options': 'nosniff' } })
const sleep = (ms) => new Promise((r) => setTimeout(r, ms))

async function body(req) {
  try {
    return await req.json()
  } catch {
    return {}
  }
}

function settingsView(cfg) {
  const k = (name) => ({ set: Boolean(cfg.keys[name]), masked: mask(cfg.keys[name]), from_env: cfg.fromEnv[name] })
  return {
    keys: { football: k('football'), odds: k('odds'), gemini: k('gemini') },
    season: cfg.season || null,
    season_effective: currentSeason(cfg),
  }
}

export default async (req) => {
  const url = new URL(req.url)
  const path = url.pathname.replace(/^\/api/, '').replace(/\/$/, '') || '/'
  const method = req.method
  try {
    let cfg = await loadSettings()
    const live = !cfg.demoForced && Boolean(cfg.keys.football)

    if (path === '/health') return json({ ok: true })

    if (path === '/status' && method === 'GET') {
      return json({
        mode: live ? 'live' : 'demo',
        demo_reason: live ? null : cfg.demoForced ? 'DEMO_MODE=true' : 'API-Football anahtarı girilmedi',
        needs_setup: !cfg.pinSet,
        services: {
          football: live ? 'live' : 'demo',
          odds: live ? (cfg.keys.odds ? 'live' : 'estimated') : 'demo',
          ai: live ? (cfg.keys.gemini ? cfg.geminiModel : 'rule-based') : 'demo',
        },
        season: currentSeason(cfg),
        timezone: 'Europe/Istanbul',
        risk_modes: Object.fromEntries(Object.entries(MODES).map(([k, v]) => [k, { label: v.label, description: v.description }])),
      })
    }

    if (path === '/setup' && method === 'POST') {
      if (cfg.pinSet) return json({ detail: 'PIN zaten oluşturulmuş.' }, 409)
      const b = await body(req)
      await setPin(cfg, b.pin)
      return json({ ok: true })
    }

    // ---- Buradan sonrası PIN ister --------------------------------------
    if (!cfg.pinSet) return json({ detail: 'Önce bir erişim PIN’i oluşturun.', code: 'setup_required' }, 401)
    if (!checkPin(cfg, req.headers.get('x-app-pin'))) {
      await sleep(700) // kaba kuvvet denemelerini yavaşlat
      return json({ detail: 'PIN gerekli veya hatalı.', code: 'pin_required' }, 401)
    }

    if (path === '/login' && method === 'POST') return json({ ok: true })

    if (path === '/settings' && method === 'GET') {
      return json({ ...settingsView(cfg), quota: await quotaNotes() })
    }
    if (path === '/settings' && method === 'POST') {
      const b = await body(req)
      if (b.new_pin) await setPin(cfg, b.new_pin)
      cfg = await loadSettings()
      await updateKeys(cfg, { football: b.football, odds: b.odds, gemini: b.gemini, season: b.season })
      cfg = await loadSettings()
      return json({ ...settingsView(cfg), quota: await quotaNotes() })
    }

    if (path === '/leagues') return json(LEAGUES.map((l) => ({ id: l.id, code: l.code, name: l.name, country: l.country })))

    if (path === '/fixtures') return json(live ? await fixturesList(cfg) : await demo.fixtures())

    const m = path.match(/^\/matches\/(\d+)\/analysis$/)
    if (m) {
      const mode = url.searchParams.get('mode') || 'balanced'
      const refresh = url.searchParams.get('refresh') === 'true'
      const id = Number(m[1])
      return json(live ? await analyze(cfg, id, mode, refresh) : await demo.analysis(id, mode, refresh))
    }

    return json({ detail: 'Bulunamadı' }, 404)
  } catch (e) {
    if (e instanceof NotFound || /Maç bulunamadı/.test(e.message)) return json({ detail: e.message }, 404)
    if (e instanceof ProviderError) return json({ detail: `Veri servisi hatası: ${e.message}` }, 502)
    if (/PIN|anahtar|Sezon|Geçersiz/.test(e.message)) return json({ detail: e.message }, 400)
    console.error(e)
    return json({ detail: 'Sunucu hatası. Netlify fonksiyon günlüklerine bakın.' }, 500)
  }
}

export const config = { path: '/api/*' }
