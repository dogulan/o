"""REST API uç noktaları."""
from __future__ import annotations

from datetime import datetime, time, timedelta, timezone
from typing import Literal

from fastapi import APIRouter, HTTPException, Query

from .. import cache
from ..config import get_settings
from ..engine.risk import MODES
from ..leagues import LEAGUES, public_league
from ..services import analyzer, data
from ..services.normalize import ProviderError, fold

router = APIRouter(prefix="/api")


@router.get("/health")
async def health():
    return {"ok": True}


@router.get("/status")
async def status():
    s = get_settings()
    start_of_day = datetime.combine(s.today(), time(0, 0), tzinfo=s.tz).astimezone(timezone.utc)
    start_of_month = datetime.combine(s.today().replace(day=1), time(0, 0), tzinfo=s.tz).astimezone(timezone.utc)
    return {
        "mode": "demo" if s.demo else "live",
        "demo_reason": ("DEMO_MODE=true" if s.DEMO_MODE else "API_FOOTBALL_KEY tanımlı değil") if s.demo else None,
        "services": {
            "football": "demo" if s.demo else "live",
            "odds": "demo" if s.demo else ("live" if s.odds_live else "estimated"),
            "ai": "demo" if s.demo else (s.GEMINI_MODEL if s.gemini_live else "rule-based"),
        },
        "season": s.season(),
        "timezone": s.TIMEZONE,
        "now": s.now().isoformat(timespec="seconds"),
        "api_calls_today": cache.call_stats(start_of_day),
        "api_calls_month": cache.call_stats(start_of_month),
        "cache": cache.counts(),
        "ttl_hours": {"stats": s.STATS_TTL_HOURS, "odds": s.ODDS_TTL_HOURS, "analysis": s.ANALYSIS_TTL_HOURS},
        "risk_modes": {k: {"label": v["label"], "description": v["description"]} for k, v in MODES.items()},
    }


@router.get("/leagues")
async def leagues():
    return [public_league(lg) for lg in LEAGUES]


def _range_bounds(range_: str):
    s = get_settings()
    today = s.today()
    if range_ == "today":
        return today, today
    if range_ == "tomorrow":
        t = today + timedelta(days=1)
        return t, t
    return today, today + timedelta(days=data.WINDOW_DAYS - 1)


@router.get("/fixtures")
async def fixtures(
    range: Literal["today", "tomorrow", "week"] = "week",  # noqa: A002
    leagues: str | None = Query(None, description="Virgülle ayrılmış lig ID listesi"),
    q: str | None = Query(None, description="Takım adı araması"),
):
    league_ids = [int(x) for x in leagues.split(",") if x.strip().isdigit()] if leagues else None
    items, metas = await data.all_fixtures(league_ids)
    start, end = _range_bounds(range)
    items = [f for f in items if start <= datetime.fromisoformat(f["kickoff"]).date() <= end]
    if q and q.strip():
        needle = fold(q.strip())
        items = [f for f in items if needle in fold(f["home"]["name"]) or needle in fold(f["away"]["name"])
                 or needle in fold(f["league"]["name"])]

    odds = await data.preview_odds(items)
    status_map = analyzer.analysis_status([f["id"] for f in items])
    out = []
    for f in items:
        base = (odds.get(str(f["id"])) or {}).get("base") or {}
        out.append({
            **f,
            "preview_odds": {k: base.get(k) for k in ("1", "X", "2")} if base else None,
            "analysis_status": status_map.get(f["id"], {}),
        })
    errors = [m for m in metas if m.get("error")]
    return {"count": len(out), "range": range, "fixtures": out,
            "errors": [{"league_id": m["league_id"], "error": m["error"], "stale": m["stale"]} for m in errors]}


@router.get("/matches/{fixture_id}")
async def match(fixture_id: int):
    f = await data.find_fixture(fixture_id)
    if not f:
        raise HTTPException(404, "Maç bulunamadı")
    odds = await data.odds_for_fixture(f)
    return {**f, "odds": odds, "analysis_status": analyzer.analysis_status([fixture_id])[fixture_id]}


@router.get("/matches/{fixture_id}/analysis")
async def match_analysis(
    fixture_id: int,
    mode: Literal["balanced", "high_odds"] = "balanced",
    refresh: bool = False,
):
    try:
        return await analyzer.analyze(fixture_id, mode, refresh=refresh)
    except analyzer.NotFound as e:
        raise HTTPException(404, str(e)) from e
    except ProviderError as e:  # dış servis hatalarını kullanıcıya anlaşılır döndür
        raise HTTPException(502, f"Veri servisi hatası: {e}") from e
