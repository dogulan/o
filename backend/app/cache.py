"""Kota korumalı önbellek yardımcıları.

- get(): geçerli kayıt varsa döner; `allow_stale=True` ile süresi dolmuş kaydı da
  döndürebilir (dış API hata verdiğinde son bilinen veriyi göstermek için).
- put(): upsert.
- key_lock(): aynı anahtar için eşzamanlı isteklerin API'yi iki kez çağırmasını engeller.
"""
from __future__ import annotations

import asyncio
import json
from dataclasses import dataclass
from datetime import datetime, timedelta, timezone
from typing import Any, Iterable

from sqlalchemy import delete, func, select

from .database import (
    AnalysisCache,
    ApiCallLog,
    FixturesCache,
    OddsCache,
    SessionLocal,
    StatsCache,
    utcnow,
)

CacheModel = type[FixturesCache] | type[StatsCache] | type[OddsCache] | type[AnalysisCache]


@dataclass
class CacheHit:
    data: Any
    created_at: datetime
    expires_at: datetime
    stale: bool
    source: str


def _aware(dt: datetime) -> datetime:
    return dt if dt.tzinfo else dt.replace(tzinfo=timezone.utc)


def get(model: CacheModel, key: str, allow_stale: bool = False) -> CacheHit | None:
    with SessionLocal() as s:
        row = s.scalar(select(model).where(model.cache_key == key))
        if row is None:
            return None
        expires = _aware(row.expires_at)
        stale = expires <= utcnow()
        if stale and not allow_stale:
            return None
        return CacheHit(json.loads(row.payload), _aware(row.created_at), expires, stale, row.source)


def put(model: CacheModel, key: str, data: Any, *, ttl: timedelta | None = None,
        expires_at: datetime | None = None, source: str = "live") -> CacheHit:
    now = utcnow()
    exp = expires_at.astimezone(timezone.utc) if expires_at else now + (ttl or timedelta(hours=1))
    payload = json.dumps(data, ensure_ascii=False, default=str)
    with SessionLocal() as s:
        row = s.scalar(select(model).where(model.cache_key == key))
        if row is None:
            row = model(cache_key=key, payload=payload, source=source, created_at=now, expires_at=exp)
            s.add(row)
        else:
            row.payload, row.source, row.created_at, row.expires_at = payload, source, now, exp
        s.commit()
    return CacheHit(data, now, exp, False, source)


def existing_keys(model: CacheModel, keys: Iterable[str]) -> set[str]:
    keys = list(keys)
    if not keys:
        return set()
    with SessionLocal() as s:
        rows = s.scalars(
            select(model.cache_key).where(model.cache_key.in_(keys), model.expires_at > utcnow())
        ).all()
    return set(rows)


def delete_key(model: CacheModel, key: str) -> None:
    with SessionLocal() as s:
        s.execute(delete(model).where(model.cache_key == key))
        s.commit()


def purge_expired(older_than: timedelta = timedelta(days=3)) -> int:
    """Uzun süre önce dolmuş kayıtları temizler (stale fallback için kısa süre tutulur)."""
    limit = utcnow() - older_than
    total = 0
    with SessionLocal() as s:
        for model in (FixturesCache, StatsCache, OddsCache, AnalysisCache):
            total += s.execute(delete(model).where(model.expires_at < limit)).rowcount or 0
        s.execute(delete(ApiCallLog).where(ApiCallLog.created_at < utcnow() - timedelta(days=35)))
        s.commit()
    return total


def counts() -> dict[str, dict[str, int]]:
    out: dict[str, dict[str, int]] = {}
    now = utcnow()
    with SessionLocal() as s:
        for model in (FixturesCache, StatsCache, OddsCache, AnalysisCache):
            total = s.scalar(select(func.count()).select_from(model)) or 0
            valid = s.scalar(select(func.count()).select_from(model).where(model.expires_at > now)) or 0
            out[model.__tablename__] = {"total": total, "valid": valid}
    return out


# ---- API çağrı günlüğü ------------------------------------------------------

def log_call(service: str, endpoint: str, status_code: int, note: str = "") -> None:
    with SessionLocal() as s:
        s.add(ApiCallLog(service=service, endpoint=endpoint[:255], status_code=status_code, note=note[:255]))
        s.commit()


def call_stats(since: datetime) -> dict[str, dict[str, Any]]:
    out: dict[str, dict[str, Any]] = {}
    with SessionLocal() as s:
        rows = s.execute(
            select(ApiCallLog.service, func.count()).where(ApiCallLog.created_at >= since).group_by(ApiCallLog.service)
        ).all()
        for service, n in rows:
            last = s.scalar(
                select(ApiCallLog).where(ApiCallLog.service == service).order_by(ApiCallLog.id.desc()).limit(1)
            )
            out[service] = {"calls": n, "last_note": last.note if last else ""}
    return out


# ---- Anahtar kilitleri ------------------------------------------------------

_locks: dict[str, asyncio.Lock] = {}


def key_lock(key: str) -> asyncio.Lock:
    lock = _locks.get(key)
    if lock is None:
        lock = _locks[key] = asyncio.Lock()
    return lock
