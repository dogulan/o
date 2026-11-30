import { useState } from 'react'
import { api, AuthError, pinStore } from '../lib/api'
import { IconShield } from './Icons'

/** PIN oluşturma (ilk kurulum) veya PIN girişi ekranı. */
export default function AccessGate({ setup, onDone }) {
  const [pin, setPin] = useState('')
  const [pin2, setPin2] = useState('')
  const [error, setError] = useState(null)
  const [busy, setBusy] = useState(false)

  const submit = async (e) => {
    e.preventDefault()
    setError(null)
    if (!/^\d{4,12}$/.test(pin)) return setError('PIN 4–12 haneli rakamlardan oluşmalı.')
    if (setup && pin !== pin2) return setError('PIN’ler eşleşmiyor.')
    setBusy(true)
    try {
      if (setup) await api.setup(pin)
      pinStore.set(pin)
      await api.login()
      onDone()
    } catch (err) {
      pinStore.set('')
      setError(err instanceof AuthError ? 'PIN hatalı.' : err.message)
    } finally {
      setBusy(false)
    }
  }

  const input = 'num w-full rounded-xl bg-black/30 px-4 py-3 text-center text-[20px] font-bold tracking-[.4em] text-white ring-1 ring-white/10 focus:outline-none focus:ring-brand-500/60'
  return (
    <div className="flex min-h-[70dvh] items-center justify-center px-4">
      <form onSubmit={submit} className="card w-full max-w-sm space-y-4 p-6">
        <div className="flex flex-col items-center gap-2 text-center">
          <span className="flex h-12 w-12 items-center justify-center rounded-2xl bg-brand-500/15 text-brand-300"><IconShield size={24} /></span>
          <h2 className="text-[18px] font-extrabold text-white">{setup ? 'Erişim PIN’i oluşturun' : 'PIN girin'}</h2>
          <p className="text-[13px] text-slate-400">
            {setup
              ? 'Bu PIN, sitenizi ve API kotanızı yabancılara karşı korur. Bu cihaz PIN’i hatırlar.'
              : 'Bu cihazda ilk kez açıyorsunuz veya PIN değişti.'}
          </p>
        </div>
        <input id="pin" type="password" inputMode="numeric" autoComplete={setup ? 'new-password' : 'current-password'} placeholder="••••" value={pin} onChange={(e) => setPin(e.target.value.replace(/\D/g, ''))} className={input} autoFocus />
        {setup && (
          <input id="pin2" type="password" inputMode="numeric" autoComplete="new-password" placeholder="Tekrar" value={pin2} onChange={(e) => setPin2(e.target.value.replace(/\D/g, ''))} className={input} />
        )}
        {error && <p className="rounded-lg bg-rose-500/10 px-3 py-2 text-center text-[13px] text-rose-200 ring-1 ring-rose-500/25">{error}</p>}
        <button type="submit" disabled={busy} className="btn-primary w-full py-3">{busy ? 'Kontrol ediliyor…' : setup ? 'PIN’i kaydet' : 'Giriş'}</button>
      </form>
    </div>
  )
}
