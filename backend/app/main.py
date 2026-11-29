"""FastAPI giriş noktası.

Geliştirme:  uvicorn app.main:app --reload   (backend/ klasöründe)
Üretim:      frontend/dist varsa aynı porttan statik olarak servis edilir.
"""
from __future__ import annotations

import logging
from contextlib import asynccontextmanager

from fastapi import FastAPI
from fastapi.middleware.cors import CORSMiddleware
from fastapi.middleware.gzip import GZipMiddleware
from fastapi.responses import FileResponse
from fastapi.staticfiles import StaticFiles

from . import cache
from .config import ROOT_DIR, get_settings
from .database import init_db
from .routers.api import router as api_router

logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s [%(name)s] %(message)s")
log = logging.getLogger("app")


@asynccontextmanager
async def lifespan(_: FastAPI):
    init_db()
    removed = cache.purge_expired()
    s = get_settings()
    log.info("Mod: %s | Oran: %s | AI: %s | temizlenen eski önbellek: %d",
             "DEMO" if s.demo else "CANLI",
             "demo" if s.demo else ("canlı" if s.odds_live else "tahmini"),
             "demo" if s.demo else (s.GEMINI_MODEL if s.gemini_live else "kural tabanlı"),
             removed)
    yield


app = FastAPI(title="Haftalık Maç & Kupon Analiz API", version="1.0.0", lifespan=lifespan)
app.add_middleware(GZipMiddleware, minimum_size=1024)
app.add_middleware(
    CORSMiddleware,
    allow_origins=get_settings().cors_origins,
    allow_methods=["*"],
    allow_headers=["*"],
)
app.include_router(api_router)

# ---- Derlenmiş frontend'i (varsa) aynı porttan servis et ------------------
DIST = ROOT_DIR / "frontend" / "dist"
if DIST.is_dir():
    app.mount("/assets", StaticFiles(directory=DIST / "assets"), name="assets")

    @app.get("/{full_path:path}", include_in_schema=False)
    async def spa(full_path: str):
        candidate = (DIST / full_path).resolve()
        if full_path and candidate.is_file() and DIST.resolve() in candidate.parents:
            return FileResponse(candidate)
        return FileResponse(DIST / "index.html")
