"""Kural tabanlı analiz sentezi (Demo modu ve Gemini erişilemediğinde yedek).

Zorunlu JSON şemasını motor çıktısından, somut istatistiklerle doldurur.
"""
from __future__ import annotations

import re
from datetime import datetime

from ..engine.risk import MODES

FORBIDDEN = [
    (re.compile(r"%\s*100|yüzde\s*yüz", re.I), "yüksek olasılık"),
    (re.compile(r"\bkesinlikle\b", re.I), "büyük olasılıkla"),
    (re.compile(r"\bkesin\b", re.I), "güçlü"),
    (re.compile(r"\bgaranti\w*", re.I), "güçlü"),
]


def sanitize(text: str) -> str:
    """'%100 kesin' benzeri kesinlik iddialarını yumuşatır."""
    for pattern, repl in FORBIDDEN:
        text = pattern.sub(repl, text)
    return text.strip()


def pct(x: float) -> str:
    return f"%{x * 100:.1f}"


def _wdl(matches: list[dict]) -> tuple[int, int, int]:
    return (sum(m["result"] == "W" for m in matches), sum(m["result"] == "D" for m in matches),
            sum(m["result"] == "L" for m in matches))


def _avg(vals: list[float]) -> float:
    return sum(vals) / len(vals) if vals else 0.0


def support_text(c: dict) -> str:
    s = c["support"]
    parts = []
    if s["form_n"]:
        parts.append(f"ilgili son {s['form_n']} iç/dış saha maçında {s['form_hits']} kez")
    if s["h2h_n"]:
        parts.append(f"son {s['h2h_n']} H2H maçında {s['h2h_hits']} kez")
    return (", ".join(parts) + " gerçekleşti") if parts else "geçmiş veri sınırlı"


def market_name(c: dict) -> str:
    return {"Kombine": "Kombine (Sonuç + Gol)"}.get(c["group"], c["group"])


def format_absence(a: dict) -> str:
    detail = f" ({a['detail']})" if a.get("detail") else ""
    return sanitize(f"{a['team']}: {a['player']} — {a['status']}{detail}")


def alternative_entry(c: dict) -> dict:
    return {
        "pick": c["label"],
        "odds": c["odds"],
        "confidence_score": c["confidence_score"],
        "short_reason": sanitize(
            f"Model {pct(c['p'])}, oran {c['odds']:.2f}, value {c['edge'] * 100:+.1f}%; {support_text(c)}."
        ),
    }


def risk_warnings(fixture: dict, mode: str, pick: dict, model: dict, stats: dict,
                  absences: list[dict], notes: list[str]) -> list[str]:
    w: list[str] = list(notes)
    probs = model["probs"]
    key = pick["key"]
    if any(part in ("1", "2") for part in key.split("&")) and probs["X"] >= 0.26:
        w.append(f"Beraberlik olasılığı {pct(probs['X'])}: maç sonucu bileşeni için ciddi risk.")
    if pick["odds_source"] == "estimated":
        w.append("Bu seçenek için piyasada oran bulunamadı; oran modelden tahmin edildi, bahis sitesindeki güncel oranı kontrol edin.")
    cons = model["xg"]["consistency"]
    if cons < 0.75:
        w.append(f"Sezon geneli ile son form arasında belirgin fark var (tutarlılık {pct(cons)}); performans dalgalı.")
    season_n = sum((stats[s].get("season") or {}).get(k, 0) or 0 for s in ("home", "away") for k in ("played_home", "played_away"))
    if season_n < 12:
        w.append("Sezon başı / küçük örneklem: istatistikler yanıltıcı olabilir.")
    if len(absences) >= 3:
        w.append(f"Toplam {len(absences)} kadro eksiği/şüphesi var; ilk 11 netleşmeden oranlar değişebilir.")
    if mode == "high_odds":
        w.append("Yüksek oranlı tercih: tutma olasılığı düşüktür; kasanın küçük bir yüzdesiyle oynanmalı.")
    if fixture["status"] != "NS":
        w.append("Maç başladı veya bitti; analiz maç öncesi verilere dayanır.")
    w.append("Futbolda sürpriz her zaman mümkündür; hiçbir tahmin risksiz değildir.")
    return [sanitize(x) for x in dict.fromkeys(w)][:6]


def reasoning(fixture: dict, pick: dict, model_base: dict, model_final: dict, stats: dict,
              revised: bool) -> list[str]:
    home, away = fixture["home"]["name"], fixture["away"]["name"]
    lh, la = model_final["lambda_home"], model_final["lambda_away"]
    b: list[str] = [
        f"Poisson modeli (sezon %40 + son 5 iç/dış saha formu %60): beklenen gol {home} {lh:.2f} – "
        f"{la:.2f} {away}, toplam {lh + la:.2f}.",
        f"{pick['label']} için model olasılığı {pct(pick['p'])}; {pick['odds']:.2f} oranının ima ettiği olasılık "
        f"{pct(1 / pick['odds'])} → value {pick['edge'] * 100:+.1f}%.",
        f"İstatistik desteği: bu tahmin {support_text(pick)}.",
    ]
    hf, af = stats["home"].get("venue_form") or [], stats["away"].get("venue_form") or []
    if hf and af:
        hw, hd, hl = _wdl(hf)
        aw, ad, al = _wdl(af)
        b.append(
            f"{home} son {len(hf)} iç saha maçında {hw}G {hd}B {hl}M (maç başı {_avg([m['gf'] for m in hf]):.1f} attı / "
            f"{_avg([m['ga'] for m in hf]):.1f} yedi); {away} son {len(af)} dış saha maçında {aw}G {ad}B {al}M "
            f"({_avg([m['gf'] for m in af]):.1f} / {_avg([m['ga'] for m in af]):.1f})."
        )
    if revised:
        k = pick["key"]
        before, after = model_base["probs"][k], model_final["probs"][k]
        if abs(after - before) >= 0.005:
            b.append(f"Kadro/gündem revizyonu: {pick['label']} olasılığı {pct(before)} → {pct(after)} olarak güncellendi.")
        else:
            b.append("Kadro/gündem haberleri bu tahmini anlamlı şekilde etkilemiyor.")
    return [sanitize(x) for x in b][:5]


def build(fixture: dict, mode: str, selection: dict, model_base: dict, model_final: dict,
          stats: dict, absences: list[dict], revised: bool, extra_warnings: list[str] | None = None) -> dict:
    ranked = selection["ranked"]
    pick = ranked[0]
    alts = [alternative_entry(c) for c in ranked[1:3]]
    return {
        "primary_pick": pick["label"],
        "market": market_name(pick),
        "odds": pick["odds"],
        "confidence_score": pick["confidence_score"],
        "risk_level": pick["risk_level"],
        "value_edge_percent": round(pick["edge"] * 100, 1),
        "reasoning_bullets": reasoning(fixture, pick, model_base, model_final, stats, revised),
        "key_absences": [format_absence(a) for a in absences][:8],
        "risk_warnings": risk_warnings(fixture, mode, pick, model_final, stats, absences,
                                       selection["notes"] + (extra_warnings or [])),
        "alternatives": alts,
    }


def mode_info(mode: str) -> dict:
    cfg = MODES[mode]
    return {"key": mode, "label": cfg["label"], "description": cfg["description"]}


def iso_now() -> str:
    return datetime.now().astimezone().isoformat(timespec="seconds")
