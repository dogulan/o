const BASE = (import.meta.env.VITE_API_BASE || '').replace(/\/$/, '')

async function request(path, { signal } = {}) {
  const res = await fetch(`${BASE}${path}`, { signal, headers: { Accept: 'application/json' } })
  if (!res.ok) {
    let detail = `HTTP ${res.status}`
    try {
      const body = await res.json()
      detail = body.detail || detail
    } catch {
      /* yanıt JSON değil */
    }
    throw new Error(detail)
  }
  return res.json()
}

export const api = {
  status: (opts) => request('/api/status', opts),
  leagues: (opts) => request('/api/leagues', opts),
  fixtures: (opts) => request('/api/fixtures?range=week', opts),
  analysis: (id, mode, refresh = false, opts) =>
    request(`/api/matches/${id}/analysis?mode=${mode}${refresh ? '&refresh=true' : ''}`, opts),
}
