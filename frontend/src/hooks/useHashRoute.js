import { useCallback, useEffect, useState } from 'react'

function parse() {
  const h = window.location.hash.replace(/^#/, '')
  const m = h.match(/^\/match\/(\d+)/)
  return { matchId: m ? Number(m[1]) : null }
}

export function useHashRoute() {
  const [route, setRoute] = useState(parse)
  useEffect(() => {
    const on = () => setRoute(parse())
    window.addEventListener('hashchange', on)
    return () => window.removeEventListener('hashchange', on)
  }, [])
  const openMatch = useCallback((id) => {
    window.location.hash = `/match/${id}`
  }, [])
  const goHome = useCallback(() => {
    if (window.history.length > 1 && window.location.hash.startsWith('#/match/')) window.history.back()
    else window.location.hash = '/'
  }, [])
  return { ...route, openMatch, goHome }
}

export function useLocalState(key, initial) {
  const [value, setValue] = useState(() => {
    try {
      const raw = localStorage.getItem(key)
      return raw != null ? JSON.parse(raw) : initial
    } catch {
      return initial
    }
  })
  useEffect(() => {
    try {
      localStorage.setItem(key, JSON.stringify(value))
    } catch {
      /* depolama kapalı olabilir */
    }
  }, [key, value])
  return [value, setValue]
}

export function useMediaQuery(query) {
  const [match, setMatch] = useState(() => window.matchMedia(query).matches)
  useEffect(() => {
    const mq = window.matchMedia(query)
    const on = () => setMatch(mq.matches)
    mq.addEventListener('change', on)
    return () => mq.removeEventListener('change', on)
  }, [query])
  return match
}
