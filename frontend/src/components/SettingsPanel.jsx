import { useEffect, useState } from 'react'
import { api, pinStore } from '../lib/api'
import { IconCheck, IconLink, IconX } from './Icons'

const SERVICES = [
  {
    key: 'football', title: 'API-Football', role: 'Fikstür, istatistik, sakatlık (zorunlu)',
    url: 'https://dashboard.api-football.com/register', free: 'Ücretsiz: 100 istek/gün',
    steps: ['Linkten ücretsiz hesap açın ve e-postanızı doğrulayın.', 'Panelde “Account → My Access” sayfasındaki API Key’i kopyalayın.'],
  },
  {
    key: 'odds', title: 'The Odds API', role: 'Bahis oranları (önerilir)',
    url: 'https://the-odds-api.com/#get-access', free: 'Ücretsiz: 500 kredi/ay',
    steps: ['“Get API Key” altında Starter (ücretsiz) planı seçin.', 'Anahtar e-postanıza gelir; kopyalayın.'],
  },
  {
    key: 'gemini', title: 'Google Gemini', role: 'Canlı haber taraması + AI analizi (önerilir)',
    url: 'https://aistudio.google.com/apikey', free: 'Ücretsiz katman mevcut',
    steps: ['Google hesabınızla giriş yapın.', '“Create API key” ile anahtar oluşturup kopyalayın.'],
  },
]

export default function SettingsPanel({ onClose, onSaved }) {
  const [info, setInfo] = useState(null)
  const [form, setForm] = useState({ football: '', odds: '', gemini: '', season: '', new_pin: '' })
  const [msg, setMsg] = useState(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    api.settings().then((d) => {
      setInfo(d)
      setForm((f) => ({ ...f, season: d.season || '' }))
    }).catch((e) => setMsg({ err: true, text: e.message }))
  }, [])

  useEffect(() => {
    document.body.style.overflow = 'hidden'
    return () => { document.body.style.overflow = '' }
  }, [])

  const save = async (e) => {
    e.preventDefault()
    setBusy(true)
    setMsg(null)
    try {
      const patch = { season: form.season }
      for (const k of ['football', 'odds', 'gemini']) if (form[k].trim()) patch[k] = form[k].trim()
      if (form.new_pin) {
        if (!/^\d{4,12}$/.test(form.new_pin)) throw new Error('Yeni PIN 4–12 haneli rakam olmalı.')
        patch.new_pin = form.new_pin
      }
      const d = await api.saveSettings(patch)
      if (form.new_pin) pinStore.set(form.new_pin)
      setInfo(d)
      setForm({ football: '', odds: '', gemini: '', season: d.season || '', new_pin: '' })
      setMsg({ err: false, text: 'Kaydedildi. Maç listesi yenileniyor…' })
      onSaved?.()
    } catch (err) {
      setMsg({ err: true, text: err.message })
    } finally {
      setBusy(false)
    }
  }

  const remove = async (k) => {
    setBusy(true)
    try {
      setInfo(await api.saveSettings({ [k]: '' }))
      onSaved?.()
    } catch (err) {
      setMsg({ err: true, text: err.message })
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="fixed inset-0 z-50">
      <div className="absolute inset-0 animate-fade-in bg-black/60" onClick={onClose} />
      <form onSubmit={save} className="absolute inset-x-0 bottom-0 flex max-h-[92dvh] animate-slide-up flex-col overflow-hidden rounded-t-3xl border-t border-white/10 bg-ink-900 sm:inset-x-auto sm:bottom-auto sm:left-1/2 sm:top-[6vh] sm:w-[560px] sm:-translate-x-1/2 sm:rounded-3xl sm:border">
        <div className="flex items-center gap-2 border-b border-white/5 px-5 py-4">
          <h2 className="text-[16px] font-extrabold text-white">Ayarlar & API Anahtarları</h2>
          <button type="button" onClick={onClose} className="ml-auto rounded-lg p-1.5 text-slate-400 hover:bg-white/5 hover:text-white" aria-label="Kapat"><IconX size={18} /></button>
        </div>
        <div className="flex-1 space-y-4 overflow-y-auto p-5">
          <p className="text-[13px] leading-relaxed text-slate-400">
            Anahtarlar sunucuda (Netlify) saklanır, tarayıcıya geri gönderilmez. API-Football anahtarı girildiği anda uygulama gerçek maçlara geçer; diğerleri eksikse yedek mod devreye girer.
          </p>
          {SERVICES.map((s) => {
            const st = info?.keys?.[s.key]
            return (
              <div key={s.key} className="rounded-2xl bg-white/[.03] p-4 ring-1 ring-white/5">
                <div className="flex items-start gap-2">
                  <div className="min-w-0 flex-1">
                    <div className="text-[14px] font-bold text-white">{s.title}</div>
                    <div className="text-[12px] text-slate-500">{s.role} · {s.free}</div>
                  </div>
                  {st?.set ? (
                    <span className="chip bg-emerald-500/10 text-emerald-300 ring-emerald-500/30"><IconCheck size={12} /> {st.masked}</span>
                  ) : (
                    <span className="chip bg-slate-500/10 text-slate-400 ring-slate-500/30">Girilmedi</span>
                  )}
                </div>
                <ol className="mt-2 list-decimal space-y-0.5 pl-5 text-[12px] text-slate-400">
                  {s.steps.map((x) => <li key={x}>{x}</li>)}
                </ol>
                <a href={s.url} target="_blank" rel="noreferrer" className="mt-2 inline-flex items-center gap-1 text-[12px] font-semibold text-sky-300 hover:underline">
                  <IconLink size={12} /> {s.url.replace('https://', '')}
                </a>
                <div className="mt-3 flex gap-2">
                  <input
                    id={`key-${s.key}`}
                    type="password"
                    autoComplete="off"
                    spellCheck="false"
                    placeholder={st?.set ? 'Değiştirmek için yeni anahtar' : 'Anahtarı yapıştırın'}
                    value={form[s.key]}
                    onChange={(e) => setForm({ ...form, [s.key]: e.target.value })}
                    disabled={st?.from_env}
                    className="w-full min-w-0 rounded-lg bg-black/30 px-3 py-2 text-[16px] text-white ring-1 ring-white/10 placeholder:text-slate-600 focus:outline-none focus:ring-brand-500/50"
                  />
                  {st?.set && !st.from_env && (
                    <button type="button" onClick={() => remove(s.key)} disabled={busy} className="btn-ghost shrink-0 px-3 text-[12px]">Sil</button>
                  )}
                </div>
                {st?.from_env && <p className="mt-1 text-[11px] text-slate-500">Netlify ortam değişkeninden geliyor; oradan değiştirin.</p>}
              </div>
            )
          })}

          <div className="grid gap-3 sm:grid-cols-2">
            <label className="block">
              <span className="label mb-1 block">Sezon (boş = otomatik: {info?.season_effective ?? '…'})</span>
              <input id="season" inputMode="numeric" placeholder="ör. 2025" value={form.season} onChange={(e) => setForm({ ...form, season: e.target.value.replace(/\D/g, '').slice(0, 4) })} className="w-full rounded-lg bg-black/30 px-3 py-2 text-[16px] text-white ring-1 ring-white/10 focus:outline-none focus:ring-brand-500/50" />
            </label>
            <label className="block">
              <span className="label mb-1 block">PIN’i değiştir (isteğe bağlı)</span>
              <input id="new-pin" type="password" inputMode="numeric" autoComplete="new-password" placeholder="Yeni PIN" value={form.new_pin} onChange={(e) => setForm({ ...form, new_pin: e.target.value.replace(/\D/g, '') })} className="w-full rounded-lg bg-black/30 px-3 py-2 text-[16px] text-white ring-1 ring-white/10 focus:outline-none focus:ring-brand-500/50" />
            </label>
          </div>

          {info?.quota && Object.keys(info.quota).length > 0 && (
            <div className="rounded-xl bg-black/20 p-3 text-[12px] text-slate-400">
              <div className="label mb-1">Son görülen kota</div>
              {Object.entries(info.quota).map(([k, v]) => <div key={k}>{k}: {v.note}</div>)}
            </div>
          )}
          {msg && <p className={`rounded-lg px-3 py-2 text-[13px] ring-1 ${msg.err ? 'bg-rose-500/10 text-rose-200 ring-rose-500/25' : 'bg-emerald-500/10 text-emerald-200 ring-emerald-500/25'}`}>{msg.text}</p>}
        </div>
        <div className="border-t border-white/5 p-4 safe-bottom">
          <button type="submit" disabled={busy} className="btn-primary w-full py-3">{busy ? 'Kaydediliyor…' : 'Kaydet'}</button>
        </div>
      </form>
    </div>
  )
}
