"""Uygulama yapılandırması (.env üzerinden)."""
from __future__ import annotations

from datetime import date, datetime
from functools import lru_cache
from pathlib import Path
from zoneinfo import ZoneInfo

from pydantic_settings import BaseSettings, SettingsConfigDict

BACKEND_DIR = Path(__file__).resolve().parent.parent
ROOT_DIR = BACKEND_DIR.parent


class Settings(BaseSettings):
    model_config = SettingsConfigDict(
        env_file=(str(ROOT_DIR / ".env"), str(BACKEND_DIR / ".env")),
        env_file_encoding="utf-8",
        extra="ignore",
    )

    DEMO_MODE: bool = False

    API_FOOTBALL_KEY: str = ""
    API_FOOTBALL_BASE_URL: str = "https://v3.football.api-sports.io"
    FOOTBALL_SEASON: str = ""

    ODDS_API_KEY: str = ""
    ODDS_API_BASE_URL: str = "https://api.the-odds-api.com/v4"
    ODDS_API_REGIONS: str = "eu"
    ODDS_MATCHDAY_WINDOW_HOURS: int = 48

    GEMINI_API_KEY: str = ""
    GEMINI_MODEL: str = "gemini-2.5-flash"
    GEMINI_BASE_URL: str = "https://generativelanguage.googleapis.com/v1beta"

    STATS_TTL_HOURS: float = 6
    ODDS_TTL_HOURS: float = 6
    ANALYSIS_TTL_HOURS: float = 4

    TIMEZONE: str = "Europe/Istanbul"
    DATABASE_URL: str = ""
    CORS_ORIGINS: str = "http://localhost:5173,http://127.0.0.1:5173"
    HTTP_TIMEOUT_SECONDS: float = 20

    # ---- Türetilen değerler -------------------------------------------------
    @property
    def demo(self) -> bool:
        """Fikstür servisi yoksa her şey demo veriden üretilir."""
        return self.DEMO_MODE or not self.API_FOOTBALL_KEY.strip()

    @property
    def odds_live(self) -> bool:
        return not self.demo and bool(self.ODDS_API_KEY.strip())

    @property
    def gemini_live(self) -> bool:
        return not self.demo and bool(self.GEMINI_API_KEY.strip())

    @property
    def tz(self) -> ZoneInfo:
        return ZoneInfo(self.TIMEZONE)

    @property
    def database_url(self) -> str:
        if self.DATABASE_URL.strip():
            return self.DATABASE_URL.strip()
        data_dir = BACKEND_DIR / "data"
        data_dir.mkdir(parents=True, exist_ok=True)
        return f"sqlite:///{data_dir / 'app.db'}"

    @property
    def cors_origins(self) -> list[str]:
        return [o.strip() for o in self.CORS_ORIGINS.split(",") if o.strip()]

    def now(self) -> datetime:
        return datetime.now(self.tz)

    def today(self) -> date:
        return self.now().date()

    def season(self) -> int:
        if self.FOOTBALL_SEASON.strip():
            return int(self.FOOTBALL_SEASON.strip())
        t = self.today()
        return t.year if t.month >= 7 else t.year - 1


@lru_cache
def get_settings() -> Settings:
    return Settings()
