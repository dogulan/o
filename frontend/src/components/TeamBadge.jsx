import { useState } from 'react'

function hue(name) {
  let h = 0
  for (const ch of name) h = (h * 31 + ch.charCodeAt(0)) % 360
  return h
}

function initials(name) {
  const words = name.replace(/[^\p{L}\p{N} ]/gu, ' ').split(' ').filter((w) => w && !/^(FC|SC|AC|AS|CF|1)$/i.test(w))
  if (!words.length) return name.slice(0, 2).toUpperCase()
  return (words.length === 1 ? words[0].slice(0, 2) : words[0][0] + words[1][0]).toUpperCase()
}

export default function TeamBadge({ team, size = 28 }) {
  const [broken, setBroken] = useState(false)
  if (team.logo && !broken) {
    return (
      <img
        src={team.logo}
        alt=""
        width={size}
        height={size}
        loading="lazy"
        onError={() => setBroken(true)}
        className="shrink-0 rounded-full bg-white/5 object-contain p-0.5"
        style={{ width: size, height: size }}
      />
    )
  }
  const h = hue(team.name)
  return (
    <span
      className="inline-flex shrink-0 items-center justify-center rounded-full font-bold text-white/90 ring-1 ring-white/10"
      style={{
        width: size, height: size, fontSize: size * 0.36,
        background: `linear-gradient(135deg, hsl(${h} 55% 38%), hsl(${(h + 40) % 360} 60% 24%))`,
      }}
      aria-hidden
    >
      {initials(team.name)}
    </span>
  )
}
