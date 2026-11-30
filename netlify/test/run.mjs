// Fonksiyonu @netlify/blobs yerine bellek içi taklitle paketleyip testi çalıştırır.
import { build } from '../../frontend/node_modules/esbuild/lib/main.js'
import { fileURLToPath } from 'node:url'
import { dirname, resolve } from 'node:path'

const here = dirname(fileURLToPath(import.meta.url))
const out = resolve(here, '.out/test.mjs')
await build({
  entryPoints: [resolve(here, 'api.test.mjs')], bundle: true, platform: 'node', format: 'esm', outfile: out,
  alias: { '@netlify/blobs': resolve(here, 'fake-blobs.mjs') }, logLevel: 'error',
})
await import(out)
