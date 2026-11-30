// backend/app/services/synthesis.py karşılığı — tarayıcı demosu ve Netlify fonksiyonu ortak kullanır.
import { ALL_MARKETS } from './engine'

const GROUP_ORDER = ['Maç Sonucu', 'Çifte Şans', 'Alt / Üst', 'Karşılıklı Gol', 'Kombine']
const KEY_ORDER = ALL_MARKETS.map((m) => m.key)
export const MAIN_KEYS = ['1', 'X', '2', '1X', 'X2', 'O1.5', 'O2.5', 'U2.5', 'BTTS_Y', 'BTTS_N']

const FORBIDDEN = [
  [/%\s*100|yüzde\s*yüz/gi, 'yüksek olasılık'],
  [/kesinlikle/gi, 'büyük olasılıkla'],
  [/(^|\s)kesin(?=\s|$|[.,;])/gi, '$1güçlü'],
  [/garanti\S*/gi, 'güçlü'],
]
export const sanitize = (t) => FORBIDDEN.reduce((s, [re, rep]) => s.replace(re, rep), t).trim()
export const pct = (x) => `%${(x * 100).toFixed(1)}`
const sgn = (x) => `${x >= 0 ? '+' : ''}${x.toFixed(1)}`
const avg = (a) => (a.length ? a.reduce((s, v) => s + v, 0) / a.length : 0)
const wdl = (ms) => ['W', 'D', 'L'].map((r) => ms.filter((m) => m.result === r).length)

export function supportText(c) {
  const s = c.support
  const parts = []
  if (s.form_n) parts.push(`ilgili son ${s.form_n} iç/dış saha maçında ${s.form_hits} kez`)
  if (s.h2h_n) parts.push(`son ${s.h2h_n} H2H maçında ${s.h2h_hits} kez`)
  return parts.length ? `${parts.join(', ')} gerçekleşti` : 'geçmiş veri sınırlı'
}
export const marketName = (c) => (c.group === 'Kombine' ? 'Kombine (Sonuç + Gol)' : c.group)
export const formatAbsence = (a) => sanitize(`${a.team}: ${a.player} — ${a.status}${a.detail ? ` (${a.detail})` : ''}`)
export const altEntry = (c) => ({
  pick: c.label, odds: c.odds, confidence_score: c.confidence_score,
  short_reason: sanitize(`Model ${pct(c.p)}, oran ${c.odds.toFixed(2)}, value ${sgn(c.edge * 100)}%; ${supportText(c)}.`),
})

export function riskWarnings(fx, mode, pick, model, stats, absences, notes) {
  const w = [...notes]
  const p = model.probs
  if (pick.key.split('&').some((x) => x === '1' || x === '2') && p.X >= 0.26)
    w.push(`Beraberlik olasılığı ${pct(p.X)}: maç sonucu bileşeni için ciddi risk.`)
  if (pick.odds_source === 'estimated')
    w.push('Bu seçenek için piyasada oran bulunamadı; oran modelden tahmin edildi, bahis sitesindeki güncel oranı kontrol edin.')
  const cons = model.xg.consistency
  if (cons < 0.75) w.push(`Sezon geneli ile son form arasında belirgin fark var (tutarlılık ${pct(cons)}); performans dalgalı.`)
  const seasonN = ['home', 'away'].reduce((s, side) => s + ((stats[side].season || {}).played_home || 0) + ((stats[side].season || {}).played_away || 0), 0)
  if (seasonN < 12) w.push('Sezon başı / küçük örneklem: istatistikler yanıltıcı olabilir.')
  if (absences.length >= 3) w.push(`Toplam ${absences.length} kadro eksiği/şüphesi var; ilk 11 netleşmeden oranlar değişebilir.`)
  if (mode === 'high_odds') w.push('Yüksek oranlı tercih: tutma olasılığı düşüktür; kasanın küçük bir yüzdesiyle oynanmalı.')
  if (fx.status !== 'NS') w.push('Maç başladı veya bitti; analiz maç öncesi verilere dayanır.')
  w.push('Futbolda sürpriz her zaman mümkündür; hiçbir tahmin risksiz değildir.')
  return [...new Set(w.map(sanitize))].slice(0, 6)
}

export function reasoning(fx, pick, base, final, stats, revised = true) {
  const home = fx.home.name
  const away = fx.away.name
  const lh = final.lambda_home
  const la = final.lambda_away
  const b = [
    `Poisson modeli (sezon %40 + son 5 iç/dış saha formu %60): beklenen gol ${home} ${lh.toFixed(2)} – ${la.toFixed(2)} ${away}, toplam ${(lh + la).toFixed(2)}.`,
    `${pick.label} için model olasılığı ${pct(pick.p)}; ${pick.odds.toFixed(2)} oranının ima ettiği olasılık ${pct(1 / pick.odds)} → value ${sgn(pick.edge * 100)}%.`,
    `İstatistik desteği: bu tahmin ${supportText(pick)}.`,
  ]
  const hf = stats.home.venue_form || []
  const af = stats.away.venue_form || []
  if (hf.length && af.length) {
    const [hw, hd, hl] = wdl(hf)
    const [aw, ad, al] = wdl(af)
    b.push(
      `${home} son ${hf.length} iç saha maçında ${hw}G ${hd}B ${hl}M (maç başı ${avg(hf.map((m) => m.gf)).toFixed(1)} attı / ${avg(hf.map((m) => m.ga)).toFixed(1)} yedi); ` +
        `${away} son ${af.length} dış saha maçında ${aw}G ${ad}B ${al}M (${avg(af.map((m) => m.gf)).toFixed(1)} / ${avg(af.map((m) => m.ga)).toFixed(1)}).`
    )
  }
  const before = base.probs[pick.key]
  const after = final.probs[pick.key]
  if (revised) b.push(
    Math.abs(after - before) >= 0.005
      ? `Kadro/gündem revizyonu: ${pick.label} olasılığı ${pct(before)} → ${pct(after)} olarak güncellendi.`
      : 'Kadro/gündem haberleri bu tahmini anlamlı şekilde etkilemiyor.'
  )
  return b.map(sanitize).slice(0, 5)
}

export function marketRows(candidates, bandKeys) {
  return candidates
    .map((c) => ({
      key: c.key, label: c.label, group: c.group, p: c.p, odds: c.odds, odds_source: c.odds_source,
      implied: c.implied, edge: c.edge, support: c.support, in_band: bandKeys.has(c.key),
    }))
    .sort((a, b) => GROUP_ORDER.indexOf(a.group) - GROUP_ORDER.indexOf(b.group) || KEY_ORDER.indexOf(a.key) - KEY_ORDER.indexOf(b.key))
}

export function pickMeta(label, model) {
  const c = model.candidates.find((x) => x.label === label)
  if (!c) return null
  return { key: c.key, label: c.label, market: c.group, odds: c.odds, odds_source: c.odds_source, p_model: c.p, p_final: c.p, support: c.support }
}

