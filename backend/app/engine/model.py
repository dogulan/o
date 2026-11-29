"""Poisson modeli + piyasa olasılıkları + oranlar + istatistik desteği -> aday tahmin listesi."""
from __future__ import annotations

from typing import Any

from .markets import ALL_MARKETS, build_odds, market_probabilities, support_for
from .poisson import display_matrix, expected_goals, score_matrix, top_scorelines

MAX_ADJ = 0.25


def absence_multipliers(items: list[dict]) -> dict[str, float]:
    """Kadro eksikleri / haber etkilerinden lambda çarpanları üretir.

    attack  -> ilgili takımın kendi λ'sını düşürür
    defence -> rakibin λ'sını artırır
    both    -> ikisi birden (savunma etkisi %60)
    """
    att_red = {"home": 0.0, "away": 0.0}
    def_inc = {"home": 0.0, "away": 0.0}
    for it in items:
        imp, side = it.get("impact"), it.get("side")
        if not imp or side not in att_red or not imp.get("value"):
            continue
        v, t = float(imp["value"]), imp.get("type")
        if t in ("attack", "both"):
            att_red[side] += v
        if t in ("defence", "both"):
            def_inc[side] += v * (0.6 if t == "both" else 1.0)
    return {
        "home": round((1 - min(MAX_ADJ, att_red["home"])) * (1 + min(MAX_ADJ, def_inc["away"])), 4),
        "away": round((1 - min(MAX_ADJ, att_red["away"])) * (1 + min(MAX_ADJ, def_inc["home"])), 4),
    }


def run_model(league: dict, stats: dict, base_odds: dict | None,
              multipliers: dict[str, float] | None = None) -> dict[str, Any]:
    xg = expected_goals(stats["home"], stats["away"], league)
    mult = multipliers or {"home": 1.0, "away": 1.0}
    lh = round(xg["lambda_home"] * mult["home"], 3)
    la = round(xg["lambda_away"] * mult["away"], 3)
    matrix = score_matrix(lh, la)
    probs = market_probabilities(matrix)
    odds = build_odds(base_odds, probs)

    hf = stats["home"].get("venue_form") or []
    af = stats["away"].get("venue_form") or []
    h2h = stats.get("h2h") or []
    home_name = stats["home"]["team"]["name"]

    candidates = []
    for key, m in ALL_MARKETS.items():
        o = odds[key]
        p = probs[key]
        candidates.append({
            "key": key, "label": m.label, "group": m.group, "kind": m.kind,
            "p": p, "odds": o["odds"], "odds_source": o["source"], "implied": o["implied"],
            "edge": round(p * o["odds"] - 1, 4),
            "support": support_for(m, hf, af, h2h, home_name),
        })

    return {
        "xg": xg,
        "lambda_home": lh, "lambda_away": la, "multipliers": mult,
        "matrix": matrix, "display_matrix": display_matrix(matrix),
        "top_scores": top_scorelines(matrix),
        "probs": probs,
        "candidates": candidates,
    }
