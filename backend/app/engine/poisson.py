"""Poisson & form tabanlı beklenen gol (lambda) modeli.

Ağırlıklandırma (şartname):
    - Sezon geneli iç/dış saha ortalamaları  -> %40
    - Son 5 iç saha (ev sahibi) / dış saha (deplasman) maçı formu -> %60

Küçük örneklemde aşırı uç değerleri önlemek için her iki bileşen lig ortalamasına
doğru hafifçe "shrink" edilir (Bayesçi düzeltme).

    λ_ev  = (Ev hücum gücü  × Dep savunma zaafı) / lig_ev_ortalaması
    λ_dep = (Dep hücum gücü × Ev savunma zaafı)  / lig_dep_ortalaması
"""
from __future__ import annotations

import math
from typing import Any

SEASON_WEIGHT = 0.40
FORM_WEIGHT = 0.60
MAX_GOALS = 10
LAMBDA_MIN, LAMBDA_MAX = 0.15, 4.20


def poisson_pmf(k: int, lam: float) -> float:
    return math.exp(-lam) * lam**k / math.factorial(k)


def _avg(values: list[float]) -> float | None:
    return sum(values) / len(values) if values else None


def _shrink(value: float | None, n: int, prior: float, k: float) -> float:
    if value is None or n <= 0:
        return prior
    return (value * n + prior * k) / (n + k)


def blend_component(season_avg: float | None, played: int, form_values: list[float],
                    league_avg: float) -> dict[str, float]:
    season_adj = _shrink(season_avg, played, league_avg, k=3)
    form_avg = _avg(form_values)
    form_adj = _shrink(form_avg, len(form_values), season_adj, k=1) if form_values else season_adj
    return {
        "season": round(season_adj, 3),
        "form": round(form_adj, 3),
        "blended": SEASON_WEIGHT * season_adj + FORM_WEIGHT * form_adj,
        "form_n": len(form_values),
    }


def _clamp_lambda(x: float) -> float:
    return max(LAMBDA_MIN, min(LAMBDA_MAX, x))


def expected_goals(home: dict, away: dict, league: dict) -> dict[str, Any]:
    """`home`/`away`: normalize edilmiş TeamStats sözlükleri (bkz. services/normalize)."""
    lh_avg, la_avg = league["avg_home"], league["avg_away"]
    hs, as_ = home.get("season") or {}, away.get("season") or {}
    hf = home.get("venue_form") or []
    af = away.get("venue_form") or []

    home_att = blend_component(hs.get("gf_home"), hs.get("played_home", 0), [m["gf"] for m in hf], lh_avg)
    home_def = blend_component(hs.get("ga_home"), hs.get("played_home", 0), [m["ga"] for m in hf], la_avg)
    away_att = blend_component(as_.get("gf_away"), as_.get("played_away", 0), [m["gf"] for m in af], la_avg)
    away_def = blend_component(as_.get("ga_away"), as_.get("played_away", 0), [m["ga"] for m in af], lh_avg)

    lam_h = _clamp_lambda(home_att["blended"] * away_def["blended"] / lh_avg)
    lam_a = _clamp_lambda(away_att["blended"] * home_def["blended"] / la_avg)

    # Sadece-sezon ve sadece-form lambdaları -> tutarlılık (düşük varyans göstergesi)
    ls_h = home_att["season"] * away_def["season"] / lh_avg
    ls_a = away_att["season"] * home_def["season"] / la_avg
    lf_h = home_att["form"] * away_def["form"] / lh_avg
    lf_a = away_att["form"] * home_def["form"] / la_avg
    diff = abs(ls_h - lf_h) + abs(ls_a - lf_a)
    consistency = max(0.0, 1.0 - diff / max(0.5, ls_h + ls_a))

    return {
        "lambda_home": round(lam_h, 3),
        "lambda_away": round(lam_a, 3),
        "consistency": round(consistency, 3),
        "weights": {"season": SEASON_WEIGHT, "form": FORM_WEIGHT},
        "league_avg": {"home": lh_avg, "away": la_avg},
        "breakdown": {
            "home_attack": home_att, "home_defence": home_def,
            "away_attack": away_att, "away_defence": away_def,
            "season_only": {"home": round(ls_h, 3), "away": round(ls_a, 3)},
            "form_only": {"home": round(lf_h, 3), "away": round(lf_a, 3)},
        },
    }


def score_matrix(lam_h: float, lam_a: float, max_goals: int = MAX_GOALS) -> list[list[float]]:
    ph = [poisson_pmf(i, lam_h) for i in range(max_goals + 1)]
    pa = [poisson_pmf(j, lam_a) for j in range(max_goals + 1)]
    m = [[ph[i] * pa[j] for j in range(max_goals + 1)] for i in range(max_goals + 1)]
    total = sum(map(sum, m))
    return [[v / total for v in row] for row in m]


def prob(matrix: list[list[float]], predicate) -> float:
    return sum(
        matrix[h][a]
        for h in range(len(matrix))
        for a in range(len(matrix[h]))
        if predicate(h, a)
    )


def top_scorelines(matrix: list[list[float]], n: int = 6) -> list[dict]:
    cells = [(matrix[h][a], h, a) for h in range(len(matrix)) for a in range(len(matrix[h]))]
    cells.sort(reverse=True)
    return [{"score": f"{h}-{a}", "p": round(p, 4)} for p, h, a in cells[:n]]


def display_matrix(matrix: list[list[float]], size: int = 6) -> list[list[float]]:
    return [[round(matrix[h][a], 4) for a in range(size)] for h in range(size)]
