"""Ortak veri yapıları, durum etiketleri ve takım adı eşleştirme."""
from __future__ import annotations

import re
import unicodedata
from datetime import datetime, timedelta
from difflib import SequenceMatcher


class ProviderError(RuntimeError):
    """Dış servis hatası (HTTP, kota, beklenmeyen yanıt)."""


STATUS_LABELS = {
    "TBD": "Saat belirsiz", "NS": "Başlamadı",
    "1H": "Canlı", "HT": "Devre arası", "2H": "Canlı", "ET": "Uzatma", "BT": "Ara",
    "P": "Penaltılar", "LIVE": "Canlı", "INT": "Durduruldu", "SUSP": "Askıya alındı",
    "FT": "Bitti", "AET": "Bitti (UZ)", "PEN": "Bitti (PEN)",
    "PST": "Ertelendi", "CANC": "İptal", "ABD": "Yarıda kaldı", "AWD": "Hükmen", "WO": "Hükmen",
}
LIVE_STATUSES = {"1H", "HT", "2H", "ET", "BT", "P", "LIVE", "INT"}
FINISHED_STATUSES = {"FT", "AET", "PEN", "AWD", "WO"}


def status_label(code: str) -> str:
    return STATUS_LABELS.get(code, code)


def fold(text: str) -> str:
    """Aksan ve büyük/küçük harf duyarsız arama için sadeleştirme (Türkçe uyumlu)."""
    text = text.replace("İ", "i").replace("I", "ı").lower().replace("ı", "i")
    text = unicodedata.normalize("NFKD", text)
    return "".join(ch for ch in text if not unicodedata.combining(ch))


_STOP = {
    "fc", "cf", "sc", "ac", "afc", "as", "sk", "fk", "bk", "club", "de", "cd", "ud", "rc", "sv",
    "vfb", "vfl", "tsg", "ssc", "us", "the", "calcio", "sad", "1", "1.", "football", "jk", "kv",
    "rsc", "krc", "ss",
}
_ALIASES = {
    "wolves": "wolverhampton", "wolverhampton wanderers": "wolverhampton",
    "man united": "manchester united", "man utd": "manchester united", "man city": "manchester city",
    "spurs": "tottenham hotspur", "tottenham": "tottenham hotspur",
    "bayern munich": "bayern munchen", "inter milan": "inter", "internazionale": "inter",
    "psg": "paris saint germain", "paris sg": "paris saint germain",
    "atletico madrid": "atletico madrid", "athletic bilbao": "athletic",
    "sporting lisbon": "sporting", "sporting cp": "sporting",
    "hearts": "heart of midlothian", "union sg": "union saint gilloise",
    "istanbul basaksehir": "basaksehir", "rizespor": "caykur rizespor",
}


def team_key(name: str) -> str:
    s = fold(name)
    s = re.sub(r"[^a-z0-9 ]", " ", s)
    s = " ".join(s.split())
    s = _ALIASES.get(s, s)
    tokens = [t for t in s.split() if t not in _STOP]
    return " ".join(tokens) or s


def name_similarity(a: str, b: str) -> float:
    ka, kb = team_key(a), team_key(b)
    if not ka or not kb:
        return 0.0
    if ka == kb:
        return 1.0
    if ka in kb or kb in ka:
        return 0.92
    ta, tb = set(ka.split()), set(kb.split())
    jacc = len(ta & tb) / len(ta | tb) if ta | tb else 0
    return max(SequenceMatcher(None, ka, kb).ratio(), jacc)


def match_odds_event(fixture: dict, events: list[dict], tolerance_hours: float = 3) -> dict | None:
    """Fikstürü, The Odds API etkinlik listesindeki en iyi eşleşmeyle bağlar."""
    ko = datetime.fromisoformat(fixture["kickoff"])
    best, best_score = None, 0.0
    for ev in events:
        try:
            ct = datetime.fromisoformat(ev["commence_time"].replace("Z", "+00:00"))
        except (KeyError, ValueError):
            continue
        if abs(ct - ko) > timedelta(hours=tolerance_hours):
            continue
        s = (name_similarity(fixture["home"]["name"], ev["home_team"])
             + name_similarity(fixture["away"]["name"], ev["away_team"])) / 2
        if s > best_score:
            best, best_score = ev, s
    return best if best_score >= 0.55 else None


def result_letter(gf: int, ga: int) -> str:
    return "W" if gf > ga else "D" if gf == ga else "L"
