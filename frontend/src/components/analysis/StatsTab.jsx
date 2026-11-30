import { pct, RESULT_TR } from '../../lib/format'
import TeamBadge from '../TeamBadge'
import { IconChart, IconLayers, IconUsers } from '../Icons'
import { Bar, Section } from './shared'

const PROB_ROWS = [
  ['1', 'MS 1'], ['X', 'MS X'], ['2', 'MS 2'], ['1X', 'Çifte Şans 1X'], ['X2', 'Çifte Şans X2'],
  ['O1.5', '1.5 Üst'], ['O2.5', '2.5 Üst'], ['U2.5', '2.5 Alt'], ['BTTS_Y', 'KG Var'], ['BTTS_N', 'KG Yok'],
]

const RES_TONE = { W: 'bg-emerald-500/20 text-emerald-300', D: 'bg-slate-500/25 text-slate-300', L: 'bg-rose-500/20 text-rose-300' }

function FormPills({ form }) {
  return (
    <div className="flex gap-1">
      {(form || '').split('').map((r, i) => (
        <span key={i} className={`num flex h-5 w-5 items-center justify-center rounded text-[10px] font-bold ${RES_TONE[r]}`}>
          {RESULT_TR[r] || r}
        </span>
      ))}
    </div>
  )
}

function LambdaCard({ team, lambda, base, att, def }) {
  return (
    <div className="rounded-xl bg-black/20 p-3 ring-1 ring-white/5">
      <div className="flex items-center gap-2">
        <TeamBadge team={team} size={22} />
        <span className="truncate text-[13px] font-semibold text-slate-200">{team.name}</span>
      </div>
      <div className="mt-2 flex items-baseline gap-2">
        <span className="num text-[28px] font-extrabold text-white">{lambda.toFixed(2)}</span>
        <span className="text-[11px] text-slate-500">beklenen gol (λ)</span>
      </div>
      {Math.abs(base - lambda) > 0.005 && (
        <div className="num text-[11px] text-amber-300">Haber revizyonu: {base.toFixed(2)} → {lambda.toFixed(2)}</div>
      )}
      <table className="mt-2 w-full text-[11px]">
        <thead className="text-slate-500">
          <tr><th className="text-left font-medium" /><th className="font-medium">Sezon</th><th className="font-medium">Son 5</th><th className="font-medium">Ağırlıklı</th></tr>
        </thead>
        <tbody className="num text-center text-slate-300">
          <tr><td className="text-left text-slate-500">Hücum</td><td>{att.season.toFixed(2)}</td><td>{att.form.toFixed(2)}</td><td className="font-bold text-white">{att.blended.toFixed(2)}</td></tr>
          <tr><td className="text-left text-slate-500">Savunma</td><td>{def.season.toFixed(2)}</td><td>{def.form.toFixed(2)}</td><td className="font-bold text-white">{def.blended.toFixed(2)}</td></tr>
        </tbody>
      </table>
    </div>
  )
}

function ScoreMatrix({ matrix, home, away }) {
  const max = Math.max(...matrix.flat())
  return (
    <div className="overflow-x-auto">
      <div className="inline-grid grid-cols-[28px_repeat(6,minmax(38px,1fr))] gap-1 text-[11px]">
        <div className="flex items-end justify-center text-[9px] text-slate-500" title={`${home} (satır) – ${away} (sütun)`}>E\D</div>
        {matrix[0].map((_, j) => <div key={j} className="num text-center font-bold text-slate-500">{j}</div>)}
        {matrix.map((row, i) => (
          <div key={i} className="contents">
            <div className="num flex items-center justify-center font-bold text-slate-500">{i}</div>
            {row.map((p, j) => {
              const t = p / max
              return (
                <div
                  key={j}
                  className="num rounded-md py-1.5 text-center font-semibold"
                  style={{
                    background: i > j ? `rgba(16,185,129,${0.08 + t * 0.6})` : i === j ? `rgba(148,163,184,${0.08 + t * 0.5})` : `rgba(139,92,246,${0.08 + t * 0.6})`,
                    color: t > 0.45 ? '#fff' : '#94a3b8',
                  }}
                  title={`${i}-${j}: ${pct(p)}`}
                >
                  {(p * 100).toFixed(1)}
                </div>
              )
            })}
          </div>
        ))}
      </div>
      <div className="mt-2 flex flex-wrap gap-3 text-[10px] text-slate-500">
        <span><span className="mr-1 inline-block h-2 w-2 rounded-sm bg-emerald-500/70" />Ev kazanır</span>
        <span><span className="mr-1 inline-block h-2 w-2 rounded-sm bg-slate-400/60" />Beraberlik</span>
        <span><span className="mr-1 inline-block h-2 w-2 rounded-sm bg-violet-500/70" />Deplasman kazanır</span>
      </div>
    </div>
  )
}

function CompareRow({ label, home, away }) {
  const max = Math.max(home || 0, away || 0, 0.1)
  return (
    <div className="grid grid-cols-[44px_1fr_auto_1fr_44px] items-center gap-2 text-[12px]">
      <span className="num text-right font-semibold text-slate-200">{home?.toFixed(2) ?? '–'}</span>
      <div className="flex justify-end"><div className="h-2 rounded-full bg-emerald-500/70" style={{ width: `${((home || 0) / max) * 100}%` }} /></div>
      <span className="w-24 text-center text-[11px] leading-tight text-slate-500 sm:w-28">{label}</span>
      <div><div className="h-2 rounded-full bg-violet-500/70" style={{ width: `${((away || 0) / max) * 100}%` }} /></div>
      <span className="num font-semibold text-slate-200">{away?.toFixed(2) ?? '–'}</span>
    </div>
  )
}

function VenueForm({ title, matches }) {
  return (
    <div>
      <div className="label mb-1.5">{title}</div>
      <div className="space-y-1">
        {matches.length === 0 && <div className="text-[12px] text-slate-500">Veri yok</div>}
        {matches.map((m, i) => (
          <div key={i} className="flex items-center gap-2 rounded-lg bg-black/20 px-2 py-1.5 text-[12px]">
            <span className={`num flex h-5 w-5 items-center justify-center rounded text-[10px] font-bold ${RES_TONE[m.result]}`}>{RESULT_TR[m.result]}</span>
            <span className="num w-[70px] text-slate-500">{m.date.slice(5).split('-').reverse().join('.')}</span>
            <span className="min-w-0 flex-1 truncate text-slate-300">{m.venue === 'H' ? 'vs' : '@'} {m.opponent}</span>
            <span className="num font-bold text-white">{m.gf}-{m.ga}</span>
          </div>
        ))}
      </div>
    </div>
  )
}

export default function StatsTab({ data }) {
  const { model, stats, match } = data
  const b = model.breakdown
  const hs = stats.home.season || {}
  const as = stats.away.season || {}
  const revised = Object.keys(model.probabilities).some((k) => Math.abs(model.probabilities[k] - model.base_probabilities[k]) > 0.004)
  return (
    <div className="space-y-3">
      <Section
        title="Poisson Beklenen Gol"
        icon={<IconChart size={16} />}
        right={<span className="text-[11px] text-slate-500">Sezon %{model.weights.season * 100} · Son 5 iç/dış saha %{model.weights.form * 100}</span>}
      >
        <div className="grid gap-3 sm:grid-cols-2">
          <LambdaCard team={match.home} lambda={model.lambda_home} base={model.base_lambda_home} att={b.home_attack} def={b.home_defence} />
          <LambdaCard team={match.away} lambda={model.lambda_away} base={model.base_lambda_away} att={b.away_attack} def={b.away_defence} />
        </div>
        <div className="mt-3 flex flex-wrap items-center gap-3 text-[11px] text-slate-500">
          <span>Toplam λ: <b className="num text-slate-200">{(model.lambda_home + model.lambda_away).toFixed(2)}</b></span>
          <span>Sezon/form tutarlılığı: <b className="num text-slate-200">{pct(model.consistency, 0)}</b></span>
          <span>Lig ort.: <b className="num text-slate-200">{model.league_avg.home} / {model.league_avg.away}</b></span>
        </div>
      </Section>

      <div className="grid gap-3 lg:grid-cols-2">
        <Section title="Piyasa Olasılıkları" icon={<IconLayers size={16} />} right={revised && <span className="text-[10px] text-amber-300">│ = revizyon öncesi</span>}>
          <div className="space-y-2">
            {PROB_ROWS.map(([k, label]) => (
              <div key={k} className="grid grid-cols-[96px_1fr_52px] items-center gap-2 text-[12px]">
                <span className="truncate text-slate-400">{label}</span>
                <Bar value={model.probabilities[k]} marker={revised ? model.base_probabilities[k] : null} />
                <span className="num text-right font-semibold text-slate-200">{pct(model.probabilities[k])}</span>
              </div>
            ))}
          </div>
        </Section>

        <Section title="Skor Olasılık Matrisi (%)" icon={<IconChart size={16} />}>
          <ScoreMatrix matrix={model.matrix} home={match.home.name} away={match.away.name} />
          <div className="mt-3 flex flex-wrap gap-1.5">
            {model.top_scores.map((s) => (
              <span key={s.score} className="num rounded-md bg-white/5 px-2 py-1 text-[11px] text-slate-300">
                <b className="text-white">{s.score}</b> {pct(s.p)}
              </span>
            ))}
          </div>
        </Section>
      </div>

      <Section title="Takım Karşılaştırması" icon={<IconUsers size={16} />}>
        <div className="mb-3 flex flex-col gap-2 text-[12px] sm:flex-row sm:items-center sm:justify-between">
          <div className="flex min-w-0 items-center gap-2"><TeamBadge team={match.home} size={20} /><b className="truncate text-slate-200">{match.home.name}</b><FormPills form={stats.home.form_string} /></div>
          <div className="flex min-w-0 items-center gap-2 sm:flex-row-reverse"><TeamBadge team={match.away} size={20} /><b className="truncate text-slate-200">{match.away.name}</b><FormPills form={stats.away.form_string} /></div>
        </div>
        <div className="space-y-2">
          <CompareRow label="İç saha gol ort." home={hs.gf_home} away={as.gf_home} />
          <CompareRow label="İç saha yenilen" home={hs.ga_home} away={as.ga_home} />
          <CompareRow label="Dış saha gol ort." home={hs.gf_away} away={as.gf_away} />
          <CompareRow label="Dış saha yenilen" home={hs.ga_away} away={as.ga_away} />
        </div>
        <div className="mt-4 grid gap-4 sm:grid-cols-2">
          <VenueForm title={`${match.home.name} · son iç saha`} matches={stats.home.venue_form || []} />
          <VenueForm title={`${match.away.name} · son dış saha`} matches={stats.away.venue_form || []} />
        </div>
      </Section>

      <Section title="Aralarındaki Son Maçlar (H2H)" icon={<IconUsers size={16} />}>
        {stats.h2h.length === 0 ? (
          <div className="text-[12px] text-slate-500">H2H verisi yok</div>
        ) : (
          <div className="space-y-1">
            {stats.h2h.map((g, i) => (
              <div key={i} className="grid grid-cols-[80px_1fr_48px_1fr] items-center gap-2 rounded-lg bg-black/20 px-2.5 py-1.5 text-[12px]">
                <span className="num text-slate-500">{g.date.split('-').reverse().join('.')}</span>
                <span className="truncate text-right text-slate-300">{g.home}</span>
                <span className="num text-center font-bold text-white">{g.home_goals ?? '-'} - {g.away_goals ?? '-'}</span>
                <span className="truncate text-slate-300">{g.away}</span>
              </div>
            ))}
          </div>
        )}
      </Section>
    </div>
  )
}
