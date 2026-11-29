"""Risk profili filtreleme: `balanced` ve `high_odds` modları."""
from __future__ import annotations

from typing import Any

MODES: dict[str, dict[str, Any]] = {
    "balanced": {
        "label": "Dengeli & Mantıklı",
        "odds_min": 1.45, "odds_max": 1.85, "odds_flex_max": 1.95,
        "min_prob": 0.62, "hard_min_odds": 1.20,
        "description": "Hedef oran 1.45–1.85 (esnek tavan 1.95), model olasılığı %62+, düşük varyans.",
    },
    "high_odds": {
        "label": "Yüksek Oran & Value",
        "odds_min": 2.30, "odds_max": 4.50,
        "min_value": 1.05,
        "description": "Hedef oran 2.30–4.50, Olasılık × Oran > 1.05 (pozitif value).",
    },
}


def _clip(x: float, lo: float = 0.0, hi: float = 1.0) -> float:
    return max(lo, min(hi, x))


def risk_level(p: float) -> str:
    if p >= 0.62:
        return "Düşük"
    if p >= 0.42:
        return "Orta"
    return "Yüksek"


def confidence(mode: str, c: dict, consistency: float) -> float:
    p, edge, sup = c["p"], c["edge"], c["support"]["rate"]
    if mode == "balanced":
        raw = 0.55 * p + 0.22 * sup + 0.13 * consistency + 0.10 * _clip((edge + 0.05) / 0.15)
        score = 1.0 + 9.0 * _clip((raw - 0.30) / 0.55)
    else:
        raw = (0.35 * _clip(p / 0.55) + 0.30 * _clip(edge / 0.30)
               + 0.20 * sup + 0.15 * consistency)
        # Yüksek oranlı tercihlerde güven skoru doğası gereği sınırlıdır
        score = min(8.0, 1.0 + 9.0 * _clip((raw - 0.15) / 0.80))
    if c["odds_source"] == "estimated":
        score -= 0.6
    return round(_clip(score, 1.0, 9.5), 1)


def _balanced_score(c: dict, consistency: float, flex: bool) -> float:
    s = 0.60 * c["p"] + 0.22 * c["support"]["rate"] + 0.10 * consistency + 0.08 * _clip(c["edge"] + 0.1, 0, 0.3)
    if flex:
        s -= 0.03
    if c["odds_source"] == "estimated":
        s -= 0.04
    return s


def _value_score(c: dict) -> float:
    s = 0.50 * _clip(c["edge"] / 0.40) + 0.30 * _clip(c["p"] / 0.45) + 0.20 * c["support"]["rate"]
    if c["odds_source"] == "estimated":
        s -= 0.10
    return s


def select(mode: str, candidates: list[dict], consistency: float) -> dict[str, Any]:
    """Mod kurallarına göre adayları sıralar. Döner: ranked (skorlu liste), fallback (bool), notes."""
    cfg = MODES[mode]
    notes: list[str] = []
    fallback = False

    if mode == "balanced":
        pool = []
        for c in candidates:
            o, p = c["odds"], c["p"]
            if o < cfg["hard_min_odds"] or p < cfg["min_prob"]:
                continue
            if cfg["odds_min"] <= o <= cfg["odds_max"]:
                pool.append((_balanced_score(c, consistency, False), c))
            elif cfg["odds_max"] < o <= cfg["odds_flex_max"]:
                pool.append((_balanced_score(c, consistency, True), c))
        if not pool:
            fallback = True
            pool = [(_balanced_score(c, consistency, True), c) for c in candidates
                    if 1.30 <= c["odds"] <= 1.95 and c["p"] >= 0.55]
            notes.append("Dengeli bant (1.45–1.85, %62+) kriterlerine tam uyan seçenek yok; kriterler esnetildi.")
        if not pool:
            pool = [(c["p"], c) for c in candidates if c["odds"] >= cfg["hard_min_odds"]]
            notes.append("Bu maç dengeli profile uygun değil; pas geçmek veya düşük tutarla oynamak düşünülmeli.")
    else:
        pool = [(_value_score(c), c) for c in candidates
                if cfg["odds_min"] <= c["odds"] <= cfg["odds_max"] and c["p"] * c["odds"] > cfg["min_value"]]
        if not pool:
            fallback = True
            pool = [(c["p"] * c["odds"], c) for c in candidates if 2.0 <= c["odds"] <= 5.0]
            notes.append("Pozitif value (Olasılık × Oran > 1.05) şartını sağlayan yüksek oranlı seçenek bulunamadı; "
                         "en yakın değerli seçenek gösteriliyor — pas geçmek mantıklı olabilir.")
        if not pool:
            pool = [(c["p"] * c["odds"], c) for c in candidates if c["odds"] >= 1.8]

    pool.sort(key=lambda t: t[0], reverse=True)

    # Aynı yöndeki (birbirini kapsayan) tahminlerin alternatiflerde tekrarını azalt
    ranked: list[dict] = []
    for score, c in pool:
        item = {**c, "score": round(score, 4)}
        item["confidence_score"] = confidence(mode, c, consistency)
        item["risk_level"] = risk_level(c["p"])
        ranked.append(item)

    # Alternatif tamamlama: havuz 3'ten küçükse moda en yakın diğer adaylarla doldur
    if len(ranked) < 3:
        used = {r["key"] for r in ranked}
        if mode == "balanced":  # bandın çevresinde en olası seçenekler
            rest = sorted((c for c in candidates if c["key"] not in used and 1.25 <= c["odds"] <= 2.2),
                          key=lambda c: -c["p"])
        else:  # yüksek oranlı bölgede en yüksek beklenen değer
            rest = sorted((c for c in candidates if c["key"] not in used and 1.9 <= c["odds"] <= 6.0),
                          key=lambda c: -(c["p"] * c["odds"]))
        for c in rest[: 3 - len(ranked)]:
            ranked.append({**c, "score": 0.0, "confidence_score": confidence(mode, c, consistency),
                           "risk_level": risk_level(c["p"]), "outside_band": True})

    return {"ranked": ranked, "fallback": fallback, "notes": notes}
