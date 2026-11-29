import { createContext, useCallback, useContext, useMemo } from 'react'
import { useLocalState } from '../hooks/useHashRoute'

const CouponContext = createContext(null)

/**
 * Kupon kalemi: { fixtureId, home, away, league, kickoff, pick, marketKey, market, odds,
 *                 probability, confidence, riskLevel, mode }
 * Bir maçtan aynı anda yalnızca bir tahmin kuponda bulunabilir (yenisi eskisinin yerini alır).
 */
export function CouponProvider({ children }) {
  const [items, setItems] = useLocalState('coupon.items.v1', [])
  const [stake, setStake] = useLocalState('coupon.stake.v1', 100)

  const add = useCallback(
    (item) => setItems((prev) => [...prev.filter((x) => x.fixtureId !== item.fixtureId), { ...item, addedAt: Date.now() }]),
    [setItems]
  )
  const remove = useCallback((fixtureId) => setItems((prev) => prev.filter((x) => x.fixtureId !== fixtureId)), [setItems])
  const clear = useCallback(() => setItems([]), [setItems])
  const has = useCallback(
    (fixtureId, marketKey) => items.some((x) => x.fixtureId === fixtureId && (!marketKey || x.marketKey === marketKey)),
    [items]
  )

  const summary = useMemo(() => {
    const n = items.length
    const totalOdds = items.reduce((acc, x) => acc * (x.odds || 1), 1)
    const probability = items.reduce((acc, x) => acc * (x.probability ?? 1 / (x.odds || 1)), 1)
    const withConf = items.filter((x) => x.confidence != null)
    const avgConfidence = withConf.length ? withConf.reduce((a, x) => a + x.confidence, 0) / withConf.length : 0
    const risk = n ? 1 - probability : 0
    const level = !n ? null : risk < 0.45 ? 'Düşük' : risk < 0.75 ? 'Orta' : 'Yüksek'
    const s = Number(stake) || 0
    return {
      n,
      totalOdds: n ? totalOdds : 0,
      probability: n ? probability : 0,
      expectedValue: n ? probability * totalOdds - 1 : 0,
      avgConfidence,
      risk,
      level,
      payout: n ? s * totalOdds : 0,
      profit: n ? s * totalOdds - s : 0,
    }
  }, [items, stake])

  const value = useMemo(
    () => ({ items, add, remove, clear, has, stake, setStake, summary }),
    [items, add, remove, clear, has, stake, setStake, summary]
  )
  return <CouponContext.Provider value={value}>{children}</CouponContext.Provider>
}

export function useCoupon() {
  const ctx = useContext(CouponContext)
  if (!ctx) throw new Error('useCoupon CouponProvider içinde kullanılmalı')
  return ctx
}
