"""Canlı mod kod yolu: API-Football + The Odds API + Gemini yanıtları sahte HTTP ile simüle edilir."""
import json
import re
from datetime import datetime, time, timedelta

import httpx
import pytest
from fastapi.testclient import TestClient

from app.config import get_settings
from app.main import app
from app.services import football_api, gemini, odds_api

calls = {"football": 0, "odds": 0, "gemini": 0}


def _kickoff():
    s = get_settings()
    return datetime.combine(s.today() + timedelta(days=1), time(20, 0), tzinfo=s.tz)


def _past(team_id, opp, home, gf, ga, days):
    d = (get_settings().today() - timedelta(days=days)).isoformat()
    h, a = ({"id": team_id, "name": "T"}, {"id": 999, "name": opp}) if home else ({"id": 999, "name": opp}, {"id": team_id, "name": "T"})
    return {"fixture": {"id": days, "date": f"{d}T18:00:00+00:00", "status": {"short": "FT"}},
            "league": {"id": 39, "name": "Premier League"}, "teams": {"home": h, "away": a},
            "goals": {"home": gf if home else ga, "away": ga if home else gf}}


def handler(request: httpx.Request) -> httpx.Response:
    url, q = request.url, dict(request.url.params)
    if url.host == "v3.football.api-sports.io":
        calls["football"] += 1
        assert request.headers["x-apisports-key"] == "fk"
        if url.path == "/fixtures" and "league" in q:
            if q["league"] != "39":
                return httpx.Response(200, json={"errors": [], "response": []})
            ko = _kickoff().isoformat()
            return httpx.Response(200, json={"errors": [], "response": [{
                "fixture": {"id": 555, "date": ko, "status": {"short": "NS", "elapsed": None}, "venue": {"name": "Emirates"}},
                "league": {"round": "Regular Season - 14"},
                "teams": {"home": {"id": 42, "name": "Arsenal", "logo": None}, "away": {"id": 49, "name": "Chelsea", "logo": None}},
                "goals": {"home": None, "away": None}}]})
        if url.path == "/fixtures" and "team" in q:
            tid = int(q["team"])
            rows = [_past(tid, f"Opp{i}", i % 2 == 0, 2 if tid == 42 else 1, 1, 7 * (i + 1)) for i in range(12)]
            return httpx.Response(200, json={"errors": [], "response": rows})
        if url.path == "/teams/statistics":
            strong = q["team"] == "42"
            return httpx.Response(200, json={"errors": [], "response": {
                "form": "WWDWL",
                "fixtures": {"played": {"home": 7, "away": 7}},
                "goals": {"for": {"average": {"home": "2.1" if strong else "1.4", "away": "1.6" if strong else "1.1"}},
                          "against": {"average": {"home": "0.7" if strong else "1.1", "away": "1.0" if strong else "1.5"}}}}})
        if url.path == "/fixtures/headtohead":
            return httpx.Response(200, json={"errors": [], "response": [
                {"fixture": {"date": "2025-03-01T15:00:00+00:00"}, "teams": {"home": {"name": "Arsenal"}, "away": {"name": "Chelsea"}},
                 "goals": {"home": 2, "away": 1}}]})
        if url.path == "/injuries":
            return httpx.Response(200, json={"errors": [], "response": [
                {"player": {"name": "B. Saka", "type": "Missing Fixture", "reason": "Hamstring Injury"},
                 "team": {"id": 42, "name": "Arsenal"}}]})
    if url.host == "api.the-odds-api.com":
        calls["odds"] += 1
        if "soccer_epl" not in url.path:
            return httpx.Response(200, json=[])
        ct = _kickoff().astimezone().isoformat()
        books = [{"key": f"b{i}", "markets": [
            {"key": "h2h", "outcomes": [{"name": "Arsenal FC", "price": 1.80 + i * 0.02}, {"name": "Chelsea FC", "price": 4.4},
                                        {"name": "Draw", "price": 3.8}]},
            {"key": "totals", "outcomes": [{"name": "Over", "price": 1.85, "point": 2.5}, {"name": "Under", "price": 1.95, "point": 2.5}]},
        ]} for i in range(3)]
        return httpx.Response(200, headers={"x-requests-remaining": "480"}, json=[
            {"home_team": "Arsenal FC", "away_team": "Chelsea FC", "commence_time": ct, "bookmakers": books}])
    if url.host == "generativelanguage.googleapis.com":
        calls["gemini"] += 1
        if handler.gemini_fail:
            return httpx.Response(500, json={"error": "boom"})
        body = json.loads(request.content)
        if body.get("tools"):
            return httpx.Response(200, json={"candidates": [{
                "content": {"parts": [{"text": "[Arsenal] Saka sakat — Etki: yüksek"}]},
                "groundingMetadata": {"webSearchQueries": ["Arsenal Chelsea team news"],
                                      "groundingChunks": [{"web": {"uri": "https://example.com/n", "title": "Haber"}}]}}]})
        prompt = body["contents"][0]["parts"][0]["text"]
        in_band = re.findall(r'- "([^"]+)" \|.*mod bandında: evet', prompt)
        others = re.findall(r'- "([^"]+)" \|', prompt)
        alts = [x for x in others if x != in_band[0]][:2]
        out = {
            "primary_pick": in_band[0], "market": "Test", "odds": 9.99, "confidence_score": 14,
            "risk_level": "Düşük", "value_edge_percent": 50,
            "reasoning_bullets": ["Bu %100 kesin bir tercih.", "Arsenal iç sahada güçlü.", "Chelsea deplasmanda zayıf."],
            "key_absences": ["Arsenal: B. Saka — Sakat"], "risk_warnings": ["Derbi atmosferi."],
            "alternatives": [{"pick": a, "odds": 1, "confidence_score": 6, "short_reason": "Test"} for a in alts],
            "adjusted_probability": 0.99, "news_summary": ["Saka sakat."],
        }
        return httpx.Response(200, json={"candidates": [{"content": {"parts": [{"text": json.dumps(out, ensure_ascii=False)}]}}]})
    return httpx.Response(404)


handler.gemini_fail = False


@pytest.fixture
def live(monkeypatch):
    monkeypatch.setenv("DEMO_MODE", "false")
    monkeypatch.setenv("API_FOOTBALL_KEY", "fk")
    monkeypatch.setenv("ODDS_API_KEY", "ok")
    monkeypatch.setenv("GEMINI_API_KEY", "gk")
    get_settings.cache_clear()
    real = httpx.AsyncClient
    factory = lambda *a, **k: real(*a, transport=httpx.MockTransport(handler), **k)  # noqa: E731
    for mod in (football_api, odds_api, gemini):
        monkeypatch.setattr(mod.httpx, "AsyncClient", factory)
    yield
    get_settings.cache_clear()


def test_live_pipeline(live):
    with TestClient(app) as c:
        st = c.get("/api/status").json()
        assert st["mode"] == "live" and st["services"]["odds"] == "live"
        fx = c.get("/api/fixtures?range=week").json()
        assert fx["count"] == 1
        f = fx["fixtures"][0]
        assert f["home"]["name"] == "Arsenal"
        assert f["preview_odds"]["1"] == pytest.approx(1.82, abs=0.01)  # 3 bahisçi ortalaması

        football_before = calls["football"]
        c.get("/api/fixtures?range=week")
        assert calls["football"] == football_before  # fikstür günde 1 kez

        a = c.get("/api/matches/555/analysis?mode=balanced").json()
        an = a["analysis"]
        assert a["meta"]["ai_engine"] == "gemini-2.5-flash"
        assert an["odds"] != 9.99  # oran motordan gelir, AI uyduramaz
        assert an["confidence_score"] <= 9.5
        assert "%100" not in " ".join(an["reasoning_bullets"])
        assert a["picks"]["primary"]["p_final"] <= a["picks"]["primary"]["p_model"] + 0.10 + 1e-9
        assert len(an["alternatives"]) == 2
        assert a["news"]["sources"][0]["uri"] == "https://example.com/n"
        assert a["odds"]["available"] is True

        stats_calls = calls["football"]
        c.get("/api/matches/555/analysis?mode=high_odds")
        assert calls["football"] == stats_calls  # istatistikler 6 saat önbellekte

        handler.gemini_fail = True
        try:
            b = c.get("/api/matches/555/analysis?mode=balanced&refresh=true").json()
        finally:
            handler.gemini_fail = False
        assert b["meta"]["ai_engine"] == "rule-based"
        assert any("AI sentezi kullanılamadı" in w or "haber araması" in w for w in b["analysis"]["risk_warnings"])
        assert any("Saka" in x for x in b["analysis"]["key_absences"])
