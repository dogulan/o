"""SQLite + SQLAlchemy ORM: önbellek tabloları ve API çağrı günlüğü."""
from __future__ import annotations

from datetime import datetime, timezone

from sqlalchemy import DateTime, Integer, String, Text, create_engine, event
from sqlalchemy.orm import DeclarativeBase, Mapped, mapped_column, sessionmaker

from .config import get_settings


def utcnow() -> datetime:
    return datetime.now(timezone.utc)


class Base(DeclarativeBase):
    pass


class _CacheMixin:
    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    cache_key: Mapped[str] = mapped_column(String(255), unique=True, index=True)
    payload: Mapped[str] = mapped_column(Text)
    source: Mapped[str] = mapped_column(String(16), default="live")  # live | demo
    created_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=utcnow)
    expires_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), index=True)


class FixturesCache(_CacheMixin, Base):
    """Haftalık fikstürler — lig başına günde en fazla 1 çekim."""
    __tablename__ = "fixtures_cache"


class StatsCache(_CacheMixin, Base):
    """Takım formu, gol ortalamaları, H2H, sakatlıklar — lazy-load, 6 saat."""
    __tablename__ = "stats_cache"


class OddsCache(_CacheMixin, Base):
    """Lig bazında toplu bahis oranları — maç günlerinde, 6 saat."""
    __tablename__ = "odds_cache"


class AnalysisCache(_CacheMixin, Base):
    """Hibrit analiz sonucu — match_id + risk_mode anahtarı, 4 saat."""
    __tablename__ = "analysis_cache"


class ApiCallLog(Base):
    """Kota takibi için dış servis çağrı günlüğü."""
    __tablename__ = "api_call_log"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    service: Mapped[str] = mapped_column(String(32), index=True)
    endpoint: Mapped[str] = mapped_column(String(255))
    status_code: Mapped[int] = mapped_column(Integer, default=0)
    note: Mapped[str] = mapped_column(String(255), default="")
    created_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=utcnow, index=True)


settings = get_settings()
_connect_args = {"check_same_thread": False} if settings.database_url.startswith("sqlite") else {}
engine = create_engine(settings.database_url, connect_args=_connect_args, future=True)

if settings.database_url.startswith("sqlite"):
    @event.listens_for(engine, "connect")
    def _sqlite_pragmas(dbapi_conn, _):  # pragma: no cover - bağlantı ayarı
        cur = dbapi_conn.cursor()
        cur.execute("PRAGMA journal_mode=WAL")
        cur.execute("PRAGMA synchronous=NORMAL")
        cur.close()

SessionLocal = sessionmaker(bind=engine, expire_on_commit=False, future=True)


def init_db() -> None:
    Base.metadata.create_all(engine)
