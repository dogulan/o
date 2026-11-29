"""Testler gerçek veritabanına dokunmaz: geçici SQLite + varsayılan demo modu."""
import os
import sys
import tempfile
from pathlib import Path

os.environ["DEMO_MODE"] = "true"
os.environ["DATABASE_URL"] = f"sqlite:///{tempfile.mkdtemp()}/test.db"
for k in ("API_FOOTBALL_KEY", "ODDS_API_KEY", "GEMINI_API_KEY"):
    os.environ[k] = ""
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
