"""The Odds API istemcisi — lig bazında toplu oran çekimi (h2h + totals)."""
from __future__ import annotations

from collections import defaultdict
from statistics import mean

import httpx

from .. import cache
from ..config import Settings
from .normalize import ProviderError


class OddsAPI:
    service = "the-odds-api"

    def __init__(self, settings: Settings):
        self.s = settings

    async def league_events(self, league: dict) -> list[dict]:
        url = f"{self.s.ODDS_API_BASE_URL.rstrip('/')}/sports/{league['odds_key']}/odds"
        params = {
            "apiKey": self.s.ODDS_API_KEY, "regions": self.s.ODDS_API_REGIONS,
            "markets": "h2h,totals", "oddsFormat": "decimal", "dateFormat": "iso",
        }
        endpoint = f"/sports/{league['odds_key']}/odds"
        try:
            async with httpx.AsyncClient() as c:
                r = await c.get(url, params=params, timeout=self.s.HTTP_TIMEOUT_SECONDS)
        except httpx.HTTPError as e:
            cache.log_call(self.service, endpoint, 0, f"network: {e.__class__.__name__}")
            raise ProviderError(f"The Odds API bağlantı hatası: {e}") from e
        remaining = r.headers.get("x-requests-remaining", "?")
        cache.log_call(self.service, endpoint, r.status_code, f"aylık kalan kredi={remaining}")
        if r.status_code == 404:
            return []  # lig şu an sezon dışı / listelenmiyor
        if r.status_code != 200:
            raise ProviderError(f"The Odds API HTTP {r.status_code}: {r.text[:200]}")
        return [self._normalize(ev) for ev in r.json()]

    @staticmethod
    def _normalize(ev: dict) -> dict:
        prices: dict[str, list[float]] = defaultdict(list)
        home, away = ev.get("home_team", ""), ev.get("away_team", "")
        books = ev.get("bookmakers") or []
        for bk in books:
            for mk in bk.get("markets") or []:
                if mk.get("key") == "h2h":
                    for o in mk.get("outcomes") or []:
                        k = "1" if o["name"] == home else "2" if o["name"] == away else "X" if o["name"] == "Draw" else None
                        if k:
                            prices[k].append(float(o["price"]))
                elif mk.get("key") == "totals":
                    for o in mk.get("outcomes") or []:
                        point = o.get("point")
                        if point in (1.5, 2.5, 3.5):
                            side = "O" if o["name"].lower() == "over" else "U"
                            prices[f"{side}{point}"].append(float(o["price"]))
        base = {k: round(mean(v), 3) for k, v in prices.items() if v}
        return {
            "home_team": home, "away_team": away, "commence_time": ev.get("commence_time", ""),
            "base": base, "bookmakers": len(books), "source": "market",
        }
