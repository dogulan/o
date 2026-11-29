const base = {
  width: 18, height: 18, viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor',
  strokeWidth: 2, strokeLinecap: 'round', strokeLinejoin: 'round', 'aria-hidden': true,
}
const make = (paths) => function Icon({ className = '', size, ...props }) {
  return (
    <svg {...base} width={size || base.width} height={size || base.height} className={className} {...props}>
      {paths}
    </svg>
  )
}

export const IconSearch = make(<><circle cx="11" cy="11" r="7" /><path d="m20 20-3.5-3.5" /></>)
export const IconX = make(<path d="M18 6 6 18M6 6l12 12" />)
export const IconBack = make(<path d="m15 18-6-6 6-6" />)
export const IconPlus = make(<path d="M12 5v14M5 12h14" />)
export const IconCheck = make(<path d="m5 12 5 5L20 7" />)
export const IconTrash = make(<><path d="M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6" /><path d="M10 11v6M14 11v6" /></>)
export const IconRefresh = make(<><path d="M21 12a9 9 0 0 1-15.3 6.4L3 16" /><path d="M3 12A9 9 0 0 1 18.3 5.6L21 8" /><path d="M21 3v5h-5M3 21v-5h5" /></>)
export const IconTicket = make(<><path d="M3 8a2 2 0 0 0 2-2h14a2 2 0 0 0 2 2v2a2 2 0 0 0 0 4v2a2 2 0 0 0-2 2H5a2 2 0 0 0-2-2v-2a2 2 0 0 0 0-4z" /><path d="M13 6v2M13 11v2M13 16v2" /></>)
export const IconAlert = make(<><path d="M10.3 3.9 1.8 18a2 2 0 0 0 1.7 3h17a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0z" /><path d="M12 9v4M12 17h.01" /></>)
export const IconInfo = make(<><circle cx="12" cy="12" r="9" /><path d="M12 16v-4M12 8h.01" /></>)
export const IconSpark = make(<path d="M12 3v3M12 18v3M3 12h3M18 12h3M5.6 5.6l2.1 2.1M16.3 16.3l2.1 2.1M5.6 18.4l2.1-2.1M16.3 7.7l2.1-2.1" />)
export const IconChart = make(<><path d="M3 3v18h18" /><path d="M7 15v3M12 10v8M17 6v12" /></>)
export const IconUsers = make(<><circle cx="9" cy="8" r="3.5" /><path d="M2.5 20a6.5 6.5 0 0 1 13 0" /><path d="M16 4.5a3.5 3.5 0 0 1 0 7M21.5 20a6.5 6.5 0 0 0-4-6" /></>)
export const IconLayers = make(<><path d="m12 3 9 5-9 5-9-5z" /><path d="m3 13 9 5 9-5" /></>)
export const IconLink = make(<><path d="M14 4h6v6" /><path d="M20 4 10 14" /><path d="M18 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h5" /></>)
export const IconClock = make(<><circle cx="12" cy="12" r="9" /><path d="M12 7v5l3 2" /></>)
export const IconBolt = make(<path d="M13 2 4 14h7l-1 8 9-12h-7z" />)
export const IconShield = make(<><path d="M12 3 4 6v6c0 5 3.5 8 8 9 4.5-1 8-4 8-9V6z" /><path d="m9 12 2 2 4-4" /></>)
export const IconChevronUp = make(<path d="m6 15 6-6 6 6" />)
