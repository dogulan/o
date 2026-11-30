// Yerel önizleme: frontend/dist + fonksiyon (bellek içi blobs). node netlify/test/serve.mjs
import { build } from '../../frontend/node_modules/esbuild/lib/main.js'
import { createServer } from 'node:http'
import { readFile } from 'node:fs/promises'
import { dirname, extname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
const here = dirname(fileURLToPath(import.meta.url))
const out = resolve(here, '.out/fn.mjs')
await build({ entryPoints: [resolve(here, '../functions/api.mjs')], bundle: true, platform: 'node', format: 'esm', outfile: out, alias: { '@netlify/blobs': resolve(here, 'fake-blobs.mjs') }, logLevel: 'error' })
const { default: handler } = await import(out)
const dist = resolve(here, '../../frontend/dist')
const types = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.webmanifest': 'application/manifest+json' }
createServer(async (req, res) => {
  if (req.url.startsWith('/api/')) {
    const chunks = []; for await (const c of req) chunks.push(c)
    const r = await handler(new Request('http://localhost' + req.url, { method: req.method, headers: req.headers, body: chunks.length ? Buffer.concat(chunks) : undefined }))
    res.writeHead(r.status, Object.fromEntries(r.headers)); return res.end(Buffer.from(await r.arrayBuffer()))
  }
  const p = resolve(dist, '.' + (req.url.split('?')[0] === '/' ? '/index.html' : req.url.split('?')[0]))
  try { const b = await readFile(p); res.writeHead(200, { 'content-type': types[extname(p)] || 'application/octet-stream' }); res.end(b) } catch { res.writeHead(404); res.end() }
}).listen(8888, () => console.log('http://localhost:8888'))
