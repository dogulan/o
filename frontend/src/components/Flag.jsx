// Sade SVG bayraklar (emoji bayraklar Windows'ta görüntülenmediği için).
function star(cx, cy, R, r, rot = -90) {
  const pts = []
  for (let i = 0; i < 10; i++) {
    const rad = ((rot + i * 36) * Math.PI) / 180
    const len = i % 2 === 0 ? R : r
    pts.push(`${(cx + len * Math.cos(rad)).toFixed(2)},${(cy + len * Math.sin(rad)).toFixed(2)}`)
  }
  return pts.join(' ')
}

const H3 = (a, b, c) => (
  <>
    <rect width="30" height="20" fill={a} />
    <rect y="6.67" width="30" height="6.67" fill={b} />
    <rect y="13.33" width="30" height="6.67" fill={c} />
  </>
)
const V3 = (a, b, c) => (
  <>
    <rect width="10" height="20" fill={a} />
    <rect x="10" width="10" height="20" fill={b} />
    <rect x="20" width="10" height="20" fill={c} />
  </>
)

const FLAGS = {
  TR: (
    <>
      <rect width="30" height="20" fill="#E30A17" />
      <circle cx="11" cy="10" r="5" fill="#fff" />
      <circle cx="12.25" cy="10" r="4" fill="#E30A17" />
      <polygon points={star(17.2, 10, 2.4, 0.95, 180)} fill="#fff" />
    </>
  ),
  'GB-ENG': (
    <>
      <rect width="30" height="20" fill="#fff" />
      <rect x="13" width="4" height="20" fill="#CE1124" />
      <rect y="8" width="30" height="4" fill="#CE1124" />
    </>
  ),
  'GB-SCT': (
    <>
      <rect width="30" height="20" fill="#005EB8" />
      <path d="M0 0 30 20M30 0 0 20" stroke="#fff" strokeWidth="3.4" />
    </>
  ),
  ES: (
    <>
      <rect width="30" height="20" fill="#AA151B" />
      <rect y="5" width="30" height="10" fill="#F1BF00" />
    </>
  ),
  DE: H3('#000', '#DD0000', '#FFCE00'),
  NL: H3('#AE1C28', '#fff', '#21468B'),
  IT: V3('#009246', '#fff', '#CE2B37'),
  FR: V3('#0055A4', '#fff', '#EF4135'),
  BE: V3('#000', '#FDDA24', '#EF3340'),
  PT: (
    <>
      <rect width="30" height="20" fill="#DA291C" />
      <rect width="12" height="20" fill="#046A38" />
      <circle cx="12" cy="10" r="3.6" fill="none" stroke="#FFE900" strokeWidth="1.3" />
      <rect x="10.6" y="8.3" width="2.8" height="3.4" rx="0.6" fill="#fff" stroke="#DA291C" strokeWidth="0.6" />
    </>
  ),
}

export default function Flag({ code, className = 'h-3.5 w-5' }) {
  return (
    <svg viewBox="0 0 30 20" className={`${className} shrink-0 overflow-hidden rounded-[3px] ring-1 ring-white/15`} aria-hidden>
      {FLAGS[code] || <rect width="30" height="20" fill="#334155" />}
    </svg>
  )
}
