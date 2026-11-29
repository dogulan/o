export default function ConfidenceGauge({ value }) {
  const v = Math.max(1, Math.min(10, value || 1))
  const frac = (v - 1) / 9
  const len = Math.PI * 48
  const color = v >= 7 ? '#34d399' : v >= 5 ? '#fbbf24' : '#fb7185'
  return (
    <div className="relative w-[96px] shrink-0 sm:w-[132px]">
      <svg viewBox="0 0 120 70" className="w-full">
        <path d="M12 62 A48 48 0 0 1 108 62" fill="none" stroke="rgba(255,255,255,.07)" strokeWidth="10" strokeLinecap="round" />
        <path
          d="M12 62 A48 48 0 0 1 108 62"
          fill="none"
          stroke={color}
          strokeWidth="10"
          strokeLinecap="round"
          strokeDasharray={`${len * frac} ${len}`}
          style={{ transition: 'stroke-dasharray 600ms ease' }}
        />
      </svg>
      <div className="absolute inset-x-0 bottom-0 text-center">
        <div className="num text-[20px] font-extrabold leading-none text-white sm:text-[26px]">{v.toFixed(1)}</div>
        <div className="mt-0.5 text-[9px] font-semibold uppercase tracking-wider text-slate-500 sm:text-[10px]">Güven / 10</div>
      </div>
    </div>
  )
}
