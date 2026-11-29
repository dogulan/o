"""API-Football (api-sports.io) istemcisi — fikstür, takım istatistikleri, form, H2H, sakatlık."""
from __future__ import annotations

import asyncio
from datetime import date, datetime
from urllib.parse import urlencode

import httpx

from .. import cache
from ..config import Settings
from ..leagues import public_league
from .normalize import FINISHED_STATUSES, ProviderError, result_letter, status_label


class FootballAPI:
    service = "api-football"

    def __init__(self, settings: Settings):
        self.s = settings
        self.headers = {"x-apisports-key": settings.API_FOOTBALL_KEY}

    async def _get(self, client: httpx.AsyncClient, path: str, params: dict) -> list:
        url = f"{self.s.API_FOOTBALL_BASE_URL.rstrip('/')}{path}"
        try:
            r = await client.get(url, params=params, headers=self.headers, timeout=self.s.HTTP_TIMEOUT_SECONDS)
        except httpx.HTTPError as e:
            cache.log_call(self.service, f"{path}?{urlencode(params)}", 0, f"network: {e.__class__.__name__}")
            raise ProviderError(f"API-Football bağlantı hatası: {e}") from e
        remaining = r.headers.get("x-ratelimit-requests-remaining", "?")
        cache.log_call(self.service, f"{path}?{urlencode(params)}", r.status_code, f"günlük kalan={remaining}")
        if r.status_code != 200:
            raise ProviderError(f"API-Football HTTP {r.status_code}")
        data = r.json()
        errors = data.get("errors")
        if errors and (isinstance(errors, (dict, list)) and len(errors) > 0):
            raise ProviderError(f"API-Football hata: {errors}")
        return data.get("response", []) or []

    # ---- Fikstür -------------------------------------------------------------
    async def fixtures(self, league: dict, start: date, end: date) -> list[dict]:
        async with httpx.AsyncClient() as c:
            rows = await self._get(c, "/fixtures", {
                "league": league["id"], "season": self.s.season(),
                "from": start.isoformat(), "to": end.isoformat(), "timezone": self.s.TIMEZONE,
            })
        out = []
        for row in rows:
            fx, teams, goals = row["fixture"], row["teams"], row.get("goals") or {}
            ko = datetime.fromisoformat(fx["date"]).astimezone(self.s.tz)
            code = (fx.get("status") or {}).get("short", "NS")
            out.append({
                "id": fx["id"],
                "league_id": league["id"],
                "league": public_league(league),
                "round": (row.get("league") or {}).get("round", ""),
                "kickoff": ko.isoformat(),
                "timestamp": int(ko.timestamp()),
                "status": code, "status_label": status_label(code),
                "minute": (fx.get("status") or {}).get("elapsed"),
                "venue": (fx.get("venue") or {}).get("name") or "",
                "home": {"id": teams["home"]["id"], "name": teams["home"]["name"], "logo": teams["home"].get("logo")},
                "away": {"id": teams["away"]["id"], "name": teams["away"]["name"], "logo": teams["away"].get("logo")},
                "score": {"home": goals.get("home"), "away": goals.get("away")},
            })
        return sorted(out, key=lambda f: (f["timestamp"], f["id"]))

    # ---- İstatistik paketi -----------------------------------------------------
    @staticmethod
    def _f(v) -> float | None:
        try:
            return float(v) if v not in (None, "") else None
        except (TypeError, ValueError):
            return None

    async def _team_season(self, c, league_id: int, team_id: int) -> dict:
        rows = await self._get(c, "/teams/statistics", {"league": league_id, "season": self.s.season(), "team": team_id})
        if isinstance(rows, list):  # bu uç nokta nesne döndürür; güvenlik için
            rows = rows[0] if rows else {}
        goals, fixtures = rows.get("goals") or {}, rows.get("fixtures") or {}
        gfa = (goals.get("for") or {}).get("average") or {}
        gaa = (goals.get("against") or {}).get("average") or {}
        played = fixtures.get("played") or {}
        return {
            "season": {
                "played_home": int(played.get("home") or 0), "played_away": int(played.get("away") or 0),
                "gf_home": self._f(gfa.get("home")), "ga_home": self._f(gaa.get("home")),
                "gf_away": self._f(gfa.get("away")), "ga_away": self._f(gaa.get("away")),
            },
            "form_string_raw": (rows.get("form") or "")[-5:][::-1],
        }

    async def _team_history(self, c, team_id: int) -> list[dict]:
        rows = await self._get(c, "/fixtures", {"team": team_id, "last": 15, "timezone": self.s.TIMEZONE})
        out = []
        for row in rows:
            fx, teams, goals = row["fixture"], row["teams"], row.get("goals") or {}
            if (fx.get("status") or {}).get("short") not in FINISHED_STATUSES:
                continue
            is_home = teams["home"]["id"] == team_id
            gf, ga = (goals.get("home"), goals.get("away")) if is_home else (goals.get("away"), goals.get("home"))
            if gf is None or ga is None:
                continue
            out.append({
                "date": fx["date"][:10],
                "opponent": teams["away" if is_home else "home"]["name"],
                "venue": "H" if is_home else "A",
                "gf": gf, "ga": ga, "result": result_letter(gf, ga),
                "competition": (row.get("league") or {}).get("name", ""),
                "league_id": (row.get("league") or {}).get("id"),
            })
        out.sort(key=lambda m: m["date"], reverse=True)
        return out

    async def _h2h(self, c, home_id: int, away_id: int) -> list[dict]:
        rows = await self._get(c, "/fixtures/headtohead", {"h2h": f"{home_id}-{away_id}", "last": 6})
        out = []
        for row in rows:
            teams, goals = row["teams"], row.get("goals") or {}
            out.append({
                "date": row["fixture"]["date"][:10], "home": teams["home"]["name"], "away": teams["away"]["name"],
                "home_goals": goals.get("home"), "away_goals": goals.get("away"),
            })
        return sorted(out, key=lambda g: g["date"], reverse=True)

    async def _injuries(self, c, fixture: dict) -> list[dict]:
        rows = await self._get(c, "/injuries", {"fixture": fixture["id"]})
        out = []
        for row in rows:
            player, team = row.get("player") or {}, row.get("team") or {}
            reason = (player.get("reason") or "")
            typ = (player.get("type") or "")
            if any(w in reason.lower() for w in ("suspend", "card")):
                status = "Cezalı"
            elif "question" in typ.lower() or "doubt" in typ.lower():
                status = "Şüpheli"
            else:
                status = "Sakat"
            side = "home" if team.get("id") == fixture["home"]["id"] else "away"
            out.append({"team": team.get("name", ""), "side": side, "player": player.get("name", ""),
                        "status": status, "detail": reason, "impact": None})
        return out

    @staticmethod
    def _venue_form(history: list[dict], venue: str, league_id: int) -> list[dict]:
        same = [m for m in history if m["venue"] == venue and m.get("league_id") == league_id]
        pool = same if len(same) >= 3 else [m for m in history if m["venue"] == venue]
        return pool[:5]

    async def stats_bundle(self, league: dict, fixture: dict) -> dict:
        hid, aid = fixture["home"]["id"], fixture["away"]["id"]
        async with httpx.AsyncClient() as c:
            results = await asyncio.gather(
                self._team_season(c, league["id"], hid), self._team_season(c, league["id"], aid),
                self._team_history(c, hid), self._team_history(c, aid),
                self._h2h(c, hid, aid), self._injuries(c, fixture),
                return_exceptions=True,
            )
        hs, as_, hh, ah, h2h, inj = results
        if isinstance(hs, Exception) and isinstance(hh, Exception):
            raise ProviderError(f"İstatistik alınamadı: {hs}")
        warnings = [str(r) for r in results if isinstance(r, Exception)]

        def team(stats_res, hist_res, side, venue):
            stats_res = stats_res if isinstance(stats_res, dict) else {"season": {}, "form_string_raw": ""}
            hist = hist_res if isinstance(hist_res, list) else []
            return {
                "team": fixture[side],
                "season": stats_res["season"],
                "history": hist[:10],
                "recent_form": hist[:5],
                "venue_form": self._venue_form(hist, venue, league["id"]),
                "form_string": "".join(m["result"] for m in hist[:5]) or stats_res["form_string_raw"],
            }

        return {
            "home": team(hs, hh, "home", "H"),
            "away": team(as_, ah, "away", "A"),
            "h2h": h2h if isinstance(h2h, list) else [],
            "injuries": inj if isinstance(inj, list) else [],
            "source": "live",
            "warnings": warnings,
        }
