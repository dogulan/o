// Netlify Blobs tabanlı kota korumalı önbellek ve ayar deposu.
// Python sürümündeki SQLite tablolarının (fixtures/stats/odds/analysis_cache) karşılığı.
import { getStore } from '@netlify/blobs'

const cacheStore = () => getStore({ name: 'kupon-cache', consistency: 'strong' })
const configStore = () => getStore({ name: 'kupon-config', consistency: 'strong' })

/** Geçerli kaydı döndürür; allowStale ile süresi dolmuş kaydı da (dış API hatasında yedek). */
export async function cacheGet(key, { allowStale = false } = {}) {
  const entry = await cacheStore().get(key, { type: 'json' })
  if (!entry) return null
  const stale = entry.expires <= Date.now()
  if (stale && !allowStale) return null
  return { data: entry.data, stale, createdAt: entry.created, expires: entry.expires }
}

export async function cachePut(key, data, { ttlMs, expiresAt } = {}) {
  const now = Date.now()
  const expires = expiresAt ?? now + (ttlMs ?? 3600e3)
  await cacheStore().setJSON(key, { data, created: now, expires })
  return { data, createdAt: now, expires, stale: false }
}

export async function cacheHas(keys) {
  const out = new Set()
  await Promise.all(
    keys.map(async (k) => {
      const e = await cacheGet(k)
      if (e) out.add(k)
    })
  )
  return out
}

export async function configGet() {
  return (await configStore().get('settings', { type: 'json' })) || {}
}

export async function configPut(settings) {
  await configStore().setJSON('settings', settings)
}

/** Son görülen kota başlıkları (yalnızca üzerine yazılır; sayaç tutulmaz). */
export async function noteQuota(service, note) {
  try {
    await configStore().setJSON(`quota-${service}`, { note, at: new Date().toISOString() })
  } catch {
    /* kota notu kritik değil */
  }
}

export async function quotaNotes() {
  const out = {}
  for (const s of ['api-football', 'the-odds-api', 'gemini']) {
    const v = await configStore().get(`quota-${s}`, { type: 'json' })
    if (v) out[s] = v
  }
  return out
}
