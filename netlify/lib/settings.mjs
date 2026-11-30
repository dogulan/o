// Erişim PIN'i ve API anahtarları. Anahtarlar sunucuda (Netlify Blobs) saklanır, tarayıcıya asla dönmez.
// Netlify ortam değişkenleri tanımlıysa (API_FOOTBALL_KEY, ODDS_API_KEY, GEMINI_API_KEY) onlar önceliklidir.
import { pbkdf2Sync, randomBytes, timingSafeEqual } from 'node:crypto'
import { configGet, configPut } from './store.mjs'

const env = (k) => (globalThis.Netlify?.env.get(k) ?? process.env[k] ?? '').trim()

const hashPin = (pin, salt) => pbkdf2Sync(String(pin), salt, 120_000, 32, 'sha256').toString('hex')

export async function loadSettings() {
  const s = await configGet()
  const keys = s.keys || {}
  return {
    raw: s,
    pinSet: Boolean(s.pinHash),
    keys: {
      football: env('API_FOOTBALL_KEY') || keys.football || '',
      odds: env('ODDS_API_KEY') || keys.odds || '',
      gemini: env('GEMINI_API_KEY') || keys.gemini || '',
    },
    fromEnv: { football: Boolean(env('API_FOOTBALL_KEY')), odds: Boolean(env('ODDS_API_KEY')), gemini: Boolean(env('GEMINI_API_KEY')) },
    season: env('FOOTBALL_SEASON') || s.season || '',
    geminiModel: env('GEMINI_MODEL') || 'gemini-2.5-flash',
    demoForced: env('DEMO_MODE').toLowerCase() === 'true',
  }
}

export function checkPin(settings, pin) {
  const s = settings.raw
  if (!s.pinHash) return false
  if (!pin || !/^\d{4,12}$/.test(String(pin))) return false
  const a = Buffer.from(hashPin(pin, s.pinSalt), 'hex')
  const b = Buffer.from(s.pinHash, 'hex')
  return a.length === b.length && timingSafeEqual(a, b)
}

export async function setPin(settings, pin) {
  if (!/^\d{4,12}$/.test(String(pin || ''))) throw new Error('PIN 4-12 haneli rakamlardan oluşmalı.')
  const salt = randomBytes(16).toString('hex')
  await configPut({ ...settings.raw, pinSalt: salt, pinHash: hashPin(pin, salt) })
}

/** Anahtar güncelle: undefined = dokunma, '' = sil, metin = kaydet. */
export async function updateKeys(settings, patch) {
  const keys = { ...(settings.raw.keys || {}) }
  for (const k of ['football', 'odds', 'gemini']) {
    if (patch[k] === undefined || patch[k] === null) continue
    const v = String(patch[k]).trim()
    if (v.length > 200 || /\s/.test(v)) throw new Error(`${k} anahtarı geçersiz görünüyor.`)
    if (v) keys[k] = v
    else delete keys[k]
  }
  const season = patch.season === undefined ? settings.raw.season : String(patch.season || '').trim()
  if (season && !/^20\d\d$/.test(season)) throw new Error('Sezon 4 haneli yıl olmalı (ör. 2025).')
  await configPut({ ...settings.raw, keys, season: season || undefined })
}

export const mask = (k) => (k ? `••••${k.slice(-4)}` : null)

export function currentSeason(settings) {
  if (settings.season) return Number(settings.season)
  const now = new Date(Date.now() + 3 * 36e5)
  return now.getUTCMonth() + 1 >= 7 ? now.getUTCFullYear() : now.getUTCFullYear() - 1
}
