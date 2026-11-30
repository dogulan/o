// Tek dosya derlemesini temizler: sunucu gerektiren manifest/ikon bağlantılarını çıkarır, ikonu gömer
// ve sonucu ../demo/mac-kupon-analiz.html olarak kopyalar.
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const here = dirname(fileURLToPath(import.meta.url))
const src = resolve(here, '../dist-standalone/index.html')
const icon = readFileSync(resolve(here, '../public/icon.svg'), 'utf8')
const iconUri = `data:image/svg+xml,${encodeURIComponent(icon)}`

let html = readFileSync(src, 'utf8')
html = html
  .replace(/\s*<link rel="manifest"[^>]*>/, '')
  .replace(/href="\/icon\.svg"/g, `href="${iconUri}"`)
  .replace('<title>Maç & Kupon Analiz</title>', '<title>Maç & Kupon Analiz (Demo)</title>')

writeFileSync(src, html)
const out = resolve(here, '../../demo/mac-kupon-analiz.html')
mkdirSync(dirname(out), { recursive: true })
writeFileSync(out, html)
console.log(`✓ Tek dosya demo: ${out} (${(html.length / 1024).toFixed(0)} KB)`)
