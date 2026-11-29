"""Veri erişim cephesi: Mock / Gerçek servis seçimi + kota korumalı önbellek kuralları.

| Tablo            | Anahtar                          | Kural                                         |
|------------------|----------------------------------|-----------------------------------------------|
| fixtures_cache   | {mod}:fixtures:{lig}:{gün}       | Lig başına günde en fazla 1 çekim (gece yarısı)|
| stats_cache      | {mod}:stats:{maç}                | Yalnızca analizde (lazy), 6 saat               |
| odds_cache       | {mod}:odds:{lig}                 | Maç günlerinde lig bazında toplu, 6 saat       |
| analysis_cache   | {mod}:analysis:{maç}:{risk_mode} | 4 saat (bkz. analyzer.py)                      |
"""
from __future__ import annotations

import asyncio
import logging
from datetime import datetime, time, timedelta

from .. import cache
from ..config import get_settings
from ..database import FixturesCache, OddsCache, StatsCache
from ..leagues import LEAGUES, LEAGUES_BY_ID
from . import mock
from .football_api import FootballAPI
from .normalize import ProviderError, match_odds_event, status_label
from .odds_api import OddsAPI

log = logging.getLogger("data")
WINDOW_DAYS = 7


def prefix() -> str:
    return "demo" if get_settings().demo else "live"


def _next_midnight() -> datetime:
    s = get_settings()
    return datetime.combine(s.today() + timedelta(days=1), time(0, 0), tzinfo=s.tz)


# ---- Fikstürler -------------------------------------------------------------

async def league_fixtures(league: dict) -> tuple[list[dict], dict]:
    s = get_settings()
    today = s.today()
    key = f"{prefix()}:fixtures:{league['id']}:{today.isoformat()}"
    meta = {"league_id": league["id"], "cached": True, "stale": False, "error": None}

    hit = cache.get(FixturesCache, key)
    if hit is None:
        async with cache.key_lock(key):
            hit = cache.get(FixturesCache, key)
            if hit is None:
                meta["cached"] = False
                try:
                    if s.demo:
                        data = mock.league_fixtures(league, today, WINDOW_DAYS, s.tz)
                    else:
                        data = await FootballAPI(s).fixtures(league, today, today + timedelta(days=WINDOW_DAYS - 1))
                    hit = cache.put(FixturesCache, key, data, expires_at=_next_midnight(), source=prefix())
                except ProviderError as e:
                    log.warning("fixtures %s: %s", league["name"], e)
                    meta["error"] = str(e)
                    # Son bilinen veriye dön (önceki günlerin kaydı)
                    prev = cache.get(FixturesCache, f"{prefix()}:fixtures:{league['id']}:{(today - timedelta(days=1)).isoformat()}", allow_stale=True)
                    if prev is None:
                        return [], meta
                    hit, meta["stale"] = prev, True

    now = s.now()
    fixtures = []
    for f in hit.data:
        if s.demo:
            f = mock.apply_status(f, now)
        elif f["status"] == "NS" and datetime.fromisoformat(f["kickoff"]) <= now:
            f = {**f, "status_label": "Başladı"}  # fikstür günde 1 kez çekildiği için tahmini durum
        fixtures.append(f)
    return fixtures, meta


async def all_fixtures(league_ids: list[int] | None = None) -> tuple[list[dict], list[dict]]:
    leagues = [LEAGUES_BY_ID[i] for i in league_ids if i in LEAGUES_BY_ID] if league_ids else LEAGUES
    results = await asyncio.gather(*(league_fixtures(lg) for lg in leagues))
    fixtures, metas = [], []
    for fx, meta in results:
        fixtures += fx
        metas.append(meta)
    fixtures.sort(key=lambda f: (f["timestamp"], f["league_id"], f["id"]))
    return fixtures, metas


async def find_fixture(fixture_id: int) -> dict | None:
    s = get_settings()
    if s.demo:  # demo kimliği ligi içerir
        lg = LEAGUES_BY_ID.get(fixture_id // 10_000_000)
        if lg:
            fixtures, _ = await league_fixtures(lg)
            return next((f for f in fixtures if f["id"] == fixture_id), None)
        return None
    fixtures, _ = await all_fixtures()
    return next((f for f in fixtures if f["id"] == fixture_id), None)


# ---- İstatistikler (lazy-load) ---------------------------------------------

async def stats_bundle(fixture: dict) -> tuple[dict, dict]:
    s = get_settings()
    league = LEAGUES_BY_ID[fixture["league_id"]]
    key = f"{prefix()}:stats:{fixture['id']}"
    meta = {"cached": True, "stale": False, "error": None}
    hit = cache.get(StatsCache, key)
    if hit:
        return hit.data, meta
    async with cache.key_lock(key):
        hit = cache.get(StatsCache, key)
        if hit:
            return hit.data, meta
        meta["cached"] = False
        try:
            if s.demo:
                data = mock.stats_bundle(league, fixture, s.today())
            else:
                data = await FootballAPI(s).stats_bundle(league, fixture)
            cache.put(StatsCache, key, data, ttl=timedelta(hours=s.STATS_TTL_HOURS), source=prefix())
            return data, meta
        except ProviderError as e:
            stale = cache.get(StatsCache, key, allow_stale=True)
            if stale:
                meta.update(stale=True, error=str(e))
                return stale.data, meta
            raise


# ---- Oranlar (lig bazında toplu) -------------------------------------------

def _has_matchday(fixtures: list[dict], hours: int) -> bool:
    now = get_settings().now()
    horizon = now + timedelta(hours=hours)
    return any(f["status"] == "NS" and now <= datetime.fromisoformat(f["kickoff"]) <= horizon for f in fixtures)


async def league_odds(league: dict, fixtures: list[dict], force: bool = False) -> dict[str, dict]:
    """{fixture_id: {"base": {...}, "bookmakers": n, "source": ...}}"""
    s = get_settings()
    key = f"{prefix()}:odds:{league['id']}"
    hit = cache.get(OddsCache, key)
    if hit:
        return hit.data
    if s.demo:
        data = mock.league_odds(league, fixtures, s.today())
        cache.put(OddsCache, key, data, ttl=timedelta(hours=s.ODDS_TTL_HOURS), source="demo")
        return data
    if not s.odds_live:
        return {}
    # Kota koruma: yalnızca maç günü yaklaşan ligler için (veya analizde zorunlu ise) çek
    if not force and not _has_matchday(fixtures, s.ODDS_MATCHDAY_WINDOW_HOURS):
        stale = cache.get(OddsCache, key, allow_stale=True)
        return stale.data if stale else {}
    async with cache.key_lock(key):
        hit = cache.get(OddsCache, key)
        if hit:
            return hit.data
        try:
            events = await OddsAPI(s).league_events(league)
        except ProviderError as e:
            log.warning("odds %s: %s", league["name"], e)
            stale = cache.get(OddsCache, key, allow_stale=True)
            return stale.data if stale else {}
        data = {}
        for f in fixtures:
            ev = match_odds_event(f, events)
            if ev and ev["base"]:
                data[str(f["id"])] = {"base": ev["base"], "bookmakers": ev["bookmakers"], "source": "market",
                                      "matched": f"{ev['home_team']} - {ev['away_team']}"}
        cache.put(OddsCache, key, data, ttl=timedelta(hours=s.ODDS_TTL_HOURS), source="live")
        return data


async def odds_for_fixture(fixture: dict) -> dict | None:
    league = LEAGUES_BY_ID[fixture["league_id"]]
    fixtures, _ = await league_fixtures(league)
    odds = await league_odds(league, fixtures, force=True)
    return odds.get(str(fixture["id"]))


async def preview_odds(fixtures: list[dict]) -> dict[str, dict]:
    by_league: dict[int, list[dict]] = {}
    for f in fixtures:
        by_league.setdefault(f["league_id"], []).append(f)
    async def _one(lid: int) -> dict[str, dict]:
        lg = LEAGUES_BY_ID[lid]
        league_fx, _ = await league_fixtures(lg)
        return await league_odds(lg, league_fx)

    out: dict[str, dict] = {}
    results = await asyncio.gather(*(_one(lid) for lid in by_league))
    for r in results:
        out.update(r)
    return out


__all__ = [
    "prefix", "league_fixtures", "all_fixtures", "find_fixture", "stats_bundle",
    "league_odds", "odds_for_fixture", "preview_odds", "status_label",
]
