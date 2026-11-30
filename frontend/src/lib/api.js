const BASE = (import.meta.env.VITE_API_BASE || '').replace(/\/$/, '')
// `npm run build:standalone` ile derlenen tek dosyalık sürüm backend olmadan, tarayıcı içi demo motoruyla çalışır.
export const STANDALONE = import.meta.env.VITE_STANDALONE === 'true'
const demo = () => import('../demo/api.js')

const PIN_KEY = 'access.pin.v1'
export const pinStore = {
  get: () => {
    try {
      return localStorage.getItem(PIN_KEY) || ''
    } catch {
      return ''
    }
  },
  set: (v) => {
    try {
      if (v) localStorage.setItem(PIN_KEY, v)
      else localStorage.removeItem(PIN_KEY)
    } catch {
      /* depolama kapalı */
    }
  },
}

export class AuthError extends Error {
  constructor(message, code) {
    super(message)
    this.code = code
  }
}

async function request(path, { signal, method = 'GET', body } = {}) {
  const headers = { Accept: 'application/json' }
  const pin = pinStore.get()
  if (pin) headers['x-app-pin'] = pin
  if (body) headers['Content-Type'] = 'application/json'
  const res = await fetch(`${BASE}${path}`, { signal, method, headers, body: body ? JSON.stringify(body) : undefined })
  let data = null
  try {
    data = await res.json()
  } catch {
    /* yanıt JSON değil */
  }
  if (res.status === 401) throw new AuthError(data?.detail || 'PIN gerekli', data?.code || 'pin_required')
  if (!res.ok) throw new Error(data?.detail || `HTTP ${res.status}`)
  return data
}

export const api = STANDALONE
  ? {
      status: async () => (await demo()).status(),
      leagues: async () => (await demo()).leagues(),
      fixtures: async () => (await demo()).fixtures(),
      analysis: async (id, mode, refresh = false) => (await demo()).analysis(id, mode, refresh),
    }
  : {
      status: (opts) => request('/api/status', opts),
      leagues: (opts) => request('/api/leagues', opts),
      fixtures: (opts) => request('/api/fixtures?range=week', opts),
      analysis: (id, mode, refresh = false, opts) =>
        request(`/api/matches/${id}/analysis?mode=${mode}${refresh ? '&refresh=true' : ''}`, opts),
      setup: (pin) => request('/api/setup', { method: 'POST', body: { pin } }),
      login: () => request('/api/login', { method: 'POST' }),
      settings: () => request('/api/settings'),
      saveSettings: (patch) => request('/api/settings', { method: 'POST', body: patch }),
    }
