import { IconAlert, IconLink, IconSearch, IconUsers } from '../Icons'
import { Section } from './shared'

function statusTone(text) {
  if (/cezal/i.test(text)) return 'text-amber-300 bg-amber-500/10 ring-amber-500/25'
  if (/şüpheli|supheli/i.test(text)) return 'text-sky-300 bg-sky-500/10 ring-sky-500/25'
  return 'text-rose-300 bg-rose-500/10 ring-rose-500/25'
}

export default function SquadTab({ data }) {
  const a = data.analysis
  const news = data.news
  const providerNote = {
    demo: 'Demo modu: kadro ve gündem bilgileri örnek veridir (gerçek haber değildir).',
    gemini: 'Google Search Grounding ile son 48 saatin haberleri tarandı.',
    none: 'Canlı haber araması yapılmadı (Gemini API anahtarı tanımlı değil); yalnızca API sakatlık listesi gösteriliyor.',
  }[news.provider]
  return (
    <div className="grid gap-3 lg:grid-cols-2">
      <Section title="Kritik Eksikler & Kadro Notları" icon={<IconUsers size={16} />}>
        {a.key_absences.length === 0 ? (
          <div className="rounded-lg bg-emerald-500/[.06] px-3 py-2.5 text-[13px] text-emerald-200 ring-1 ring-emerald-500/15">
            Bildirilmiş kritik eksik yok.
          </div>
        ) : (
          <ul className="space-y-1.5">
            {a.key_absences.map((x, i) => (
              <li key={i} className={`rounded-lg px-3 py-2 text-[12.5px] leading-snug ring-1 ${statusTone(x)}`}>{x}</li>
            ))}
          </ul>
        )}
      </Section>

      <Section title="Gündem & Haber Özeti" icon={<IconSearch size={16} />}>
        <p className="mb-2 flex gap-1.5 text-[11px] text-slate-500">
          <IconAlert size={13} className="mt-0.5 shrink-0" /> {providerNote}
        </p>
        {news.summary.length === 0 ? (
          <div className="text-[12px] text-slate-500">Özetlenecek haber bulunamadı.</div>
        ) : (
          <ul className="space-y-1.5">
            {news.summary.map((s, i) => (
              <li key={i} className="rounded-lg bg-black/20 px-3 py-2 text-[12.5px] leading-snug text-slate-300">{s}</li>
            ))}
          </ul>
        )}
        {news.sources?.length > 0 && (
          <div className="mt-3">
            <div className="label mb-1.5">Kaynaklar</div>
            <div className="flex flex-col gap-1">
              {news.sources.map((s) => (
                <a key={s.uri} href={s.uri} target="_blank" rel="noreferrer" className="flex items-center gap-1.5 truncate text-[12px] text-sky-300 hover:underline">
                  <IconLink size={12} className="shrink-0" /> <span className="truncate">{s.title}</span>
                </a>
              ))}
            </div>
          </div>
        )}
        {news.queries?.length > 0 && (
          <div className="mt-2 flex flex-wrap gap-1">
            {news.queries.map((q) => <span key={q} className="rounded bg-white/5 px-1.5 py-0.5 text-[10px] text-slate-400">🔎 {q}</span>)}
          </div>
        )}
        {news.raw && (
          <details className="mt-3 text-[12px] text-slate-400">
            <summary className="cursor-pointer text-slate-500 hover:text-slate-300">Ham arama çıktısı</summary>
            <pre className="mt-2 whitespace-pre-wrap rounded-lg bg-black/30 p-2 font-sans">{news.raw}</pre>
          </details>
        )}
      </Section>
    </div>
  )
}
