// Testler için bellek içi @netlify/blobs taklidi
const stores = (globalThis.__fakeBlobs ||= new Map())
export function getStore(opts) {
  const name = typeof opts === 'string' ? opts : opts.name
  if (!stores.has(name)) stores.set(name, new Map())
  const m = stores.get(name)
  return {
    async get(key, o = {}) {
      if (!m.has(key)) return null
      const v = m.get(key)
      return o.type === 'json' ? JSON.parse(v) : v
    },
    async setJSON(key, value) { m.set(key, JSON.stringify(value)); return { modified: true } },
    async set(key, value) { m.set(key, String(value)); return { modified: true } },
    async delete(key) { m.delete(key) },
  }
}
