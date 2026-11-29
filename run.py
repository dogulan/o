#!/usr/bin/env python3
"""Tek komutla kurulum + çalıştırma (Windows / macOS / Linux).

    python run.py            Geliştirme: backend :8000 (otomatik yenileme) + frontend :5173
    python run.py --prod     Üretim: frontend derlenir, her şey tek porttan (:8000) servis edilir
    python run.py --setup    Sadece bağımlılıkları kur
    python run.py --test     Backend testlerini çalıştır
    python run.py --lan      Aynı ağdaki telefon/tabletten erişim için 0.0.0.0 üzerinde dinle
"""
from __future__ import annotations

import argparse
import hashlib
import os
import shutil
import signal
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent
BACKEND = ROOT / "backend"
FRONTEND = ROOT / "frontend"
VENV = BACKEND / ".venv"
WIN = os.name == "nt"
VPY = VENV / ("Scripts/python.exe" if WIN else "bin/python")
NPM = shutil.which("npm.cmd" if WIN else "npm") or shutil.which("npm")


def say(msg: str) -> None:
    print(f"\033[32m▶\033[0m {msg}", flush=True)


def fail(msg: str) -> None:
    print(f"\033[31m✖ {msg}\033[0m", file=sys.stderr)
    sys.exit(1)


def run(cmd: list, cwd: Path | None = None) -> None:
    r = subprocess.run([str(c) for c in cmd], cwd=cwd)
    if r.returncode != 0:
        fail(f"Komut başarısız: {' '.join(map(str, cmd))}")


def _stamp_ok(stamp: Path, *sources: Path) -> bool:
    digest = hashlib.sha256(b"".join(s.read_bytes() for s in sources if s.exists())).hexdigest()
    if stamp.exists() and stamp.read_text() == digest:
        return True
    stamp.parent.mkdir(parents=True, exist_ok=True)
    stamp.write_text(digest)
    return False


def setup(dev_deps: bool = False) -> None:
    if sys.version_info < (3, 10):
        fail("Python 3.10 veya üzeri gerekli.")
    if not NPM:
        fail("Node.js (npm) bulunamadı. https://nodejs.org adresinden Node 18+ kurun.")

    env = ROOT / ".env"
    if not env.exists():
        shutil.copy(ROOT / ".env.example", env)
        say(".env oluşturuldu (.env.example kopyalandı) — varsayılan: DEMO_MODE=true")

    if not VPY.exists():
        say("Python sanal ortamı oluşturuluyor (backend/.venv)…")
        run([sys.executable, "-m", "venv", VENV])
    req = BACKEND / ("requirements-dev.txt" if dev_deps else "requirements.txt")
    if not _stamp_ok(VENV / f".stamp-{req.stem}", BACKEND / "requirements.txt", req):
        say(f"Backend bağımlılıkları kuruluyor ({req.name})…")
        run([VPY, "-m", "pip", "install", "-q", "--upgrade", "pip"])
        run([VPY, "-m", "pip", "install", "-q", "-r", req])

    nm = FRONTEND / "node_modules"
    if not nm.exists() or not _stamp_ok(nm / ".stamp", FRONTEND / "package.json"):
        say("Frontend bağımlılıkları kuruluyor (npm install)…")
        run([NPM, "install", "--no-audit", "--no-fund"], cwd=FRONTEND)
        _stamp_ok(nm / ".stamp", FRONTEND / "package.json")


def spawn(cmd: list, cwd: Path, env: dict | None = None) -> subprocess.Popen:
    """Her süreci kendi grubunda başlat ki npm -> vite gibi alt süreçler de birlikte kapansın."""
    kw = {"creationflags": subprocess.CREATE_NEW_PROCESS_GROUP} if WIN else {"start_new_session": True}
    return subprocess.Popen([str(c) for c in cmd], cwd=cwd, env=env, **kw)


def _kill_tree(p: subprocess.Popen, force: bool = False) -> None:
    if p.poll() is not None:
        return
    if WIN:
        subprocess.run(["taskkill", "/T", "/PID", str(p.pid)] + (["/F"] if force else []), capture_output=True)
    else:
        try:
            os.killpg(p.pid, signal.SIGKILL if force else signal.SIGTERM)
        except ProcessLookupError:
            pass


def supervise(procs: list[subprocess.Popen]) -> None:
    def stop(*_):
        print("\nKapatılıyor…")
        for p in procs:
            _kill_tree(p)
        deadline = time.time() + 6
        for p in procs:
            try:
                p.wait(timeout=max(0.1, deadline - time.time()))
            except subprocess.TimeoutExpired:
                _kill_tree(p, force=True)
        sys.exit(0)

    signal.signal(signal.SIGINT, stop)
    signal.signal(signal.SIGTERM, stop)
    if WIN and hasattr(signal, "SIGBREAK"):
        signal.signal(signal.SIGBREAK, stop)
    while True:
        for p in procs:
            if p.poll() is not None:
                print(f"Bir süreç sonlandı (kod {p.returncode}); diğerleri kapatılıyor.")
                stop()
        time.sleep(0.5)


def main() -> None:
    ap = argparse.ArgumentParser(description="Haftalık Maç & Kupon Analiz başlatıcı")
    ap.add_argument("--prod", action="store_true", help="Frontend'i derle, tek porttan servis et")
    ap.add_argument("--setup", action="store_true", help="Sadece kurulum yap")
    ap.add_argument("--test", action="store_true", help="Backend testlerini çalıştır")
    ap.add_argument("--lan", action="store_true", help="Yerel ağdan erişime aç (0.0.0.0)")
    ap.add_argument("--port", type=int, default=8000, help="Backend portu (varsayılan 8000)")
    args = ap.parse_args()

    setup(dev_deps=args.test)
    if args.setup:
        say("Kurulum tamam.")
        return
    if args.test:
        run([VPY, "-m", "pytest", "-q"], cwd=BACKEND)
        return

    host = "0.0.0.0" if args.lan else "127.0.0.1"
    if args.prod:
        say("Frontend derleniyor…")
        run([NPM, "run", "build"], cwd=FRONTEND)
        say(f"Uygulama hazır → http://localhost:{args.port}")
        procs = [spawn([VPY, "-m", "uvicorn", "app.main:app", "--host", host, "--port", str(args.port)], BACKEND)]
    else:
        say(f"Backend  → http://localhost:{args.port}/docs")
        say("Frontend → http://localhost:5173   (durdurmak için Ctrl+C)")
        env = {**os.environ, "VITE_API_PROXY": f"http://127.0.0.1:{args.port}"}
        procs = [
            spawn([VPY, "-m", "uvicorn", "app.main:app", "--reload", "--host", host, "--port", str(args.port)], BACKEND),
            spawn([NPM, "run", "dev", "--", "--host", host], FRONTEND, env),
        ]
    supervise(procs)


if __name__ == "__main__":
    main()
