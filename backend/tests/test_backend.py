import os
import tempfile

os.environ["DEMO_MODE"] = "true"
os.environ["DATABASE_URL"] = f"sqlite:///{tempfile.mkdtemp()}/test.db"

import pytest  # noqa: E402
from fastapi.testclient import TestClient  # noqa: E402

from app.engine.markets import ALL_MARKETS, build_odds, market_probabilities  # noqa: E402
from app.engine.model import absence_multipliers  # noqa: E402
from app.engine.poisson import expected_goals, score_matrix  # noqa: E402
from app.engine.risk import MODES, select  # noqa: E402
from app.main import app  # noqa: E402
from app.services.normalize import name_similarity  # noqa: E402

LEAGUE = {"avg_home": 1.5, "avg_away": 1.2}


def _team(gf_h, ga_h, gf_a, ga_a, form):
    return {
        "team": {"id": 1, "name": "T"},
        "season": {"played_home": 7, "played_away": 7, "gf_home": gf_h, "ga_home": ga_h,
                   "gf_away": gf_a, "ga_away": ga_a},
        "venue_form": [{"gf": g, "ga": a, "result": "W"} for g, a in form],
    }


def test_matrix_sums_to_one_and_1x2_partition():
    m = score_matrix(1.6, 1.1)
    assert abs(sum(map(sum, m)) - 1) < 1e-9
    p = market_probabilities(m)
    assert abs(p["1"] + p["X"] + p["2"] - 1) < 1e-3
    assert abs(p["O2.5"] + p["U2.5"] - 1) < 1e-3
    assert p["1X&O1.5"] <= min(p["1X"], p["O1.5"]) + 1e-9


def test_form_weighting_60_40():
    home = _team(2.0, 1.0, 1.5, 1.5, [(3, 0)] * 5)
    away = _team(1.2, 1.2, 1.0, 1.6, [(0, 2)] * 5)
    xg = expected_goals(home, away, LEAGUE)
    att = xg["breakdown"]["home_attack"]
    assert att["blended"] == pytest.approx(0.4 * att["season"] + 0.6 * att["form"], abs=1e-3)
    assert xg["lambda_home"] > xg["lambda_away"]


def test_double_chance_odds_derived_from_market():
    probs = market_probabilities(score_matrix(1.5, 1.0))
    odds = build_odds({"1": 2.0, "X": 3.4, "2": 4.0}, probs)
    assert odds["1"]["source"] == "market"
    assert odds["1X"]["source"] == "derived"
    assert odds["1X"]["odds"] == pytest.approx(1 / (1 / 2.0 + 1 / 3.4), abs=0.01)
    assert odds["BTTS_Y"]["source"] == "estimated"


def _candidates(lh, la, base):
    probs = market_probabilities(score_matrix(lh, la))
    odds = build_odds(base, probs)
    return [{"key": k, "label": m.label, "group": m.group, "p": probs[k], "odds": odds[k]["odds"],
             "odds_source": odds[k]["source"], "implied": odds[k]["implied"],
             "edge": probs[k] * odds[k]["odds"] - 1, "support": {"rate": 0.6, "form_hits": 6, "form_n": 10,
                                                                 "h2h_hits": 0, "h2h_n": 0}}
            for k, m in ALL_MARKETS.items()]


def test_balanced_mode_respects_band():
    base = {"1": 1.9, "X": 3.6, "2": 4.2, "O1.5": 1.28, "U1.5": 3.6, "O2.5": 1.85, "U2.5": 1.95}
    sel = select("balanced", _candidates(1.8, 1.0, base), 0.9)
    top = sel["ranked"][0]
    cfg = MODES["balanced"]
    assert not sel["fallback"]
    assert cfg["odds_min"] <= top["odds"] <= cfg["odds_flex_max"]
    assert top["p"] >= cfg["min_prob"]
    assert 1.0 <= top["confidence_score"] <= 10.0


def test_high_odds_mode_requires_positive_value():
    base = {"1": 2.6, "X": 3.4, "2": 2.9, "O2.5": 2.0, "U2.5": 1.8}
    sel = select("high_odds", _candidates(1.7, 1.0, base), 0.9)
    top = sel["ranked"][0]
    if not sel["fallback"]:
        assert 2.30 <= top["odds"] <= 4.50
        assert top["p"] * top["odds"] > 1.05


def test_absence_multipliers():
    m = absence_multipliers([
        {"side": "home", "impact": {"type": "attack", "value": 0.1}},
        {"side": "home", "impact": {"type": "defence", "value": 0.05}},
    ])
    assert m["home"] == pytest.approx(0.9)
    assert m["away"] == pytest.approx(1.05)


def test_name_similarity():
    assert name_similarity("Wolverhampton Wanderers", "Wolves") > 0.9
    assert name_similarity("Bayern München", "Bayern Munich") > 0.9
    assert name_similarity("Arsenal", "Chelsea") < 0.55


REQUIRED = {"primary_pick", "market", "odds", "confidence_score", "risk_level", "value_edge_percent",
            "reasoning_bullets", "key_absences", "risk_warnings", "alternatives"}


def test_demo_api_end_to_end():
    with TestClient(app) as c:
        assert c.get("/api/status").json()["mode"] == "demo"
        assert len(c.get("/api/leagues").json()) == 10
        data = c.get("/api/fixtures?range=week").json()
        assert data["count"] > 40
        assert {f["league_id"] for f in data["fixtures"]} == {203, 39, 140, 78, 135, 61, 88, 94, 144, 179}
        fid = data["fixtures"][0]["id"]
        for mode in ("balanced", "high_odds"):
            a = c.get(f"/api/matches/{fid}/analysis", params={"mode": mode}).json()
            an = a["analysis"]
            assert set(an) == REQUIRED
            assert 1.0 <= an["confidence_score"] <= 10.0
            assert an["risk_level"] in ("Düşük", "Orta", "Yüksek")
            assert 3 <= len(an["reasoning_bullets"]) <= 5
            assert len(an["alternatives"]) == 2
            assert all(set(x) == {"pick", "odds", "confidence_score", "short_reason"} for x in an["alternatives"])
            assert "%100" not in str(an)
        again = c.get(f"/api/matches/{fid}/analysis", params={"mode": "balanced"}).json()
        assert again["meta"]["cached"] is True
        f0 = c.get("/api/fixtures?range=week").json()["fixtures"][0]
        assert f0["analysis_status"] == {"balanced": True, "high_odds": True}
        assert c.get("/api/matches/1/analysis").status_code == 404
