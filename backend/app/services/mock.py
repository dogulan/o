"""Demo / Mock veri üreticisi.

API anahtarı yokken (veya DEMO_MODE=true) 10 lig için deterministik, gerçekçi:
fikstür, sezon/form istatistikleri, H2H, kadro eksikleri, gündem notları ve
bahis oranları üretir. Aynı hafta içinde her çağrıda aynı veriyi verir.

Not: Takım adları gerçektir; skorlar, eksikler ve haberler tamamen ÖRNEK veridir.
"""
from __future__ import annotations

import hashlib
import math
import random
from datetime import date, datetime, time, timedelta
from zoneinfo import ZoneInfo

from ..engine.markets import BASE
from ..engine.model import absence_multipliers
from ..engine.poisson import expected_goals, prob, score_matrix
from ..leagues import LEAGUES, public_league
from .normalize import result_letter, status_label

SEASON_START = (8, 15)  # 15 Ağustos


def _rng(*parts) -> random.Random:
    seed = int(hashlib.sha256("|".join(map(str, parts)).encode()).hexdigest()[:16], 16)
    return random.Random(seed)


def _poisson_draw(rng: random.Random, lam: float) -> int:
    limit, k, p = math.exp(-lam), 0, 1.0
    while True:
        p *= rng.random()
        if p <= limit:
            return k
        k += 1


def _att(r: float) -> float:
    return 0.65 + (r - 50) / 40 * 0.75


def _def(r: float) -> float:
    return 1.35 - (r - 50) / 40 * 0.70


def true_lambdas(league: dict, r_home: float, r_away: float) -> tuple[float, float]:
    return (league["avg_home"] * _att(r_home) * _def(r_away),
            league["avg_away"] * _att(r_away) * _def(r_home))


def _team(league: dict, idx: int) -> dict:
    name, rating = league["teams"][idx]
    return {"id": league["id"] * 1000 + idx, "name": name, "logo": None, "rating": rating}


def _team_by_id(league: dict, team_id: int) -> dict:
    return _team(league, team_id - league["id"] * 1000)


def _season_start(d: date) -> date:
    y = d.year if (d.month, d.day) >= SEASON_START else d.year - 1
    return date(y, *SEASON_START)


# ---- Fikstür ----------------------------------------------------------------

def _round_for_week(league: dict, monday: date, tz: ZoneInfo) -> list[dict]:
    idx = next(i for i, lg in enumerate(LEAGUES) if lg["id"] == league["id"])
    iso_year, iso_week, _ = monday.isocalendar()
    rng = _rng("round", league["id"], monday.isoformat())
    order = list(range(len(league["teams"])))
    rng.shuffle(order)
    start = (idx * 3 + iso_week) % 7
    round_no = max(1, (monday - _season_start(monday)).days // 7 + 1)

    out = []
    for j in range(0, len(order) - 1, 2):
        h, a = _team(league, order[j]), _team(league, order[j + 1])
        day = monday + timedelta(days=start + rng.choice([0, 1, 1, 2]))
        hh, mm = map(int, rng.choice(league["slots"]).split(":"))
        ko = datetime.combine(day, time(hh, mm), tzinfo=tz)
        fid = league["id"] * 10_000_000 + (iso_year % 100) * 100_000 + iso_week * 1000 + j // 2
        out.append({
            "id": fid,
            "league_id": league["id"],
            "league": public_league(league),
            "round": f"{round_no}. Hafta",
            "kickoff": ko.isoformat(),
            "timestamp": int(ko.timestamp()),
            "status": "NS", "status_label": status_label("NS"), "minute": None,
            "venue": f"{h['name']} Stadyumu",
            "home": {k: h[k] for k in ("id", "name", "logo")},
            "away": {k: a[k] for k in ("id", "name", "logo")},
            "score": {"home": None, "away": None},
        })
    return out


def apply_status(fx: dict, now: datetime) -> dict:
    """Demo fikstürlerinde saate göre canlı/bitti durumu ve skoru simüle eder."""
    league = next(lg for lg in LEAGUES if lg["id"] == fx["league_id"])
    ko = datetime.fromisoformat(fx["kickoff"])
    elapsed = (now - ko).total_seconds() / 60
    fx = dict(fx)
    if elapsed < 0:
        fx.update(status="NS", minute=None, score={"home": None, "away": None})
    else:
        h, a = _team_by_id(league, fx["home"]["id"]), _team_by_id(league, fx["away"]["id"])
        lh, la = true_lambdas(league, h["rating"], a["rating"])
        rng = _rng("score", fx["id"])
        final = (_poisson_draw(rng, lh), _poisson_draw(rng, la))
        if elapsed >= 110:
            fx.update(status="FT", minute=90, score={"home": final[0], "away": final[1]})
        else:
            minute = int(min(90, elapsed if elapsed < 47 else max(46, elapsed - 17)))
            frac = minute / 90
            fx.update(status="LIVE", minute=minute,
                      score={"home": int(final[0] * frac), "away": int(final[1] * frac)})
    fx["status_label"] = status_label(fx["status"])
    return fx


def league_fixtures(league: dict, start: date, days: int, tz: ZoneInfo) -> list[dict]:
    monday = start - timedelta(days=start.weekday())
    fixtures = []
    for w in range(0, (days + start.weekday()) // 7 + 1):
        fixtures += _round_for_week(league, monday + timedelta(weeks=w), tz)
    end = start + timedelta(days=days)
    fixtures = [f for f in fixtures if start <= datetime.fromisoformat(f["kickoff"]).date() < end]
    return sorted(fixtures, key=lambda f: (f["timestamp"], f["id"]))


# ---- İstatistik -------------------------------------------------------------

def _simulate_history(league: dict, team: dict, as_of: date, rng: random.Random) -> list[dict]:
    others = [i for i in range(len(league["teams"])) if league["id"] * 1000 + i != team["id"]]
    venue = rng.choice(["H", "A"])
    matches = []
    d = as_of
    for _ in range(10):
        d -= timedelta(days=rng.choice([6, 7, 7, 8]))
        opp = _team(league, rng.choice(others))
        if venue == "H":
            lf, la = true_lambdas(league, team["rating"], opp["rating"])
        else:
            la, lf = true_lambdas(league, opp["rating"], team["rating"])
        noise = rng.gauss(1.0, 0.10)
        gf, ga = _poisson_draw(rng, max(0.1, lf * noise)), _poisson_draw(rng, max(0.1, la / noise))
        matches.append({
            "date": d.isoformat(), "opponent": opp["name"], "venue": venue,
            "gf": gf, "ga": ga, "result": result_letter(gf, ga), "competition": league["name"],
        })
        venue = "A" if venue == "H" else "H"
    return matches  # en yeni -> en eski


def team_stats(league: dict, team_id: int, as_of: date) -> dict:
    team = _team_by_id(league, team_id)
    monday = as_of - timedelta(days=as_of.weekday())
    rng = _rng("stats", team_id, monday.isoformat())
    rounds = max(3, min(2 * (len(league["teams"]) - 1), (as_of - _season_start(as_of)).days // 7))
    ph = rounds // 2
    pa = rounds - ph
    att, dfn = _att(team["rating"]), _def(team["rating"])
    n = lambda: max(0.5, rng.gauss(1.0, 0.12))  # noqa: E731
    season = {
        "played_home": ph, "played_away": pa,
        "gf_home": round(league["avg_home"] * att * n(), 2),
        "ga_home": round(league["avg_away"] * dfn * n(), 2),
        "gf_away": round(league["avg_away"] * att * n(), 2),
        "ga_away": round(league["avg_home"] * dfn * n(), 2),
    }
    history = _simulate_history(league, team, as_of, rng)
    return {
        "team": {k: team[k] for k in ("id", "name", "logo")},
        "season": season,
        "history": history,
        "recent_form": history[:5],
        "form_string": "".join(m["result"] for m in history[:5]),
    }


def h2h(league: dict, home_id: int, away_id: int, as_of: date) -> list[dict]:
    a_id, b_id = sorted((home_id, away_id))
    rng = _rng("h2h", a_id, b_id, _season_start(as_of).year)
    ta, tb = _team_by_id(league, a_id), _team_by_id(league, b_id)
    games = []
    d = as_of - timedelta(days=rng.randint(40, 120))
    for k in range(5):
        home, away = (ta, tb) if k % 2 == 0 else (tb, ta)
        lh, la = true_lambdas(league, home["rating"], away["rating"])
        games.append({
            "date": d.isoformat(), "home": home["name"], "away": away["name"],
            "home_goals": _poisson_draw(rng, lh), "away_goals": _poisson_draw(rng, la),
        })
        d -= timedelta(days=rng.randint(150, 220))
    return games


ABSENCE_POOL = [
    ("Golcü forvet (takımın gol lideri)", "Sakat", "Arka adale sakatlığı, maçta forma giymesi beklenmiyor", "attack", 0.10),
    ("Kaptan / merkez orta saha", "Cezalı", "Sarı kart cezası nedeniyle forma giyemeyecek", "both", 0.05),
    ("İlk 11 stoper", "Sakat", "Diz bağlarında zorlanma, 2-3 hafta sahalardan uzak", "defence", 0.08),
    ("Kanat oyuncusu", "Şüpheli", "Ayak bileği problemi; son antrenmana göre karar verilecek", "attack", 0.04),
    ("Birinci kaleci", "Sakat", "Parmak kırığı; yedek kaleci kalede olacak", "defence", 0.07),
    ("Sol bek", "Cezalı", "Kırmızı kart cezalısı", "defence", 0.03),
    ("Ofansif orta saha (asist lideri)", "Sakat", "Kas zorlanması, kadroya alınmadı", "attack", 0.07),
    ("Defansif orta saha", "Şüpheli", "Grip nedeniyle antrenmana çıkmadı", "defence", 0.03),
]

NEWS_POOL = [
    ("{team} teknik direktörü basın toplantısında rotasyon sinyali verdi.", "attack", 0.04),
    ("{team}, hafta içi oynadığı Avrupa kupası maçı sonrası yorgunluk riski taşıyor.", "both", 0.03),
    ("{team} cephesinde son antrenman tam kadro yapıldı; sürpriz eksik yok.", None, 0.0),
    ("{team} yönetimi teknik direktöre güvenoyu verdi; takımda moral yüksek.", None, 0.0),
    ("{team} son 3 maçtır kalesini gole kapatamadı; savunmada değişiklik bekleniyor.", "defence", 0.02),
    ("{team} yeni teknik direktörüyle ilk iç saha maçına çıkacak.", None, 0.0),
]


def absences_and_news(fixture: dict) -> tuple[list[dict], list[dict]]:
    rng = _rng("absences", fixture["id"])
    absences: list[dict] = []
    for side in ("home", "away"):
        team = fixture[side]["name"]
        n = rng.choice([0, 0, 1, 1, 2, 3])
        for role, status, detail, kind, value in rng.sample(ABSENCE_POOL, n):
            absences.append({
                "team": team, "side": side, "player": role, "status": status, "detail": detail,
                "impact": {"type": kind, "value": value},
            })
    news: list[dict] = []
    for _ in range(rng.choice([1, 2, 2])):
        side = rng.choice(["home", "away"])
        text, kind, value = rng.choice(NEWS_POOL)
        item = {"side": side, "text": text.format(team=fixture[side]["name"]),
                "impact": {"type": kind, "value": value} if kind else None}
        if item["text"] not in {n["text"] for n in news}:
            news.append(item)
    return absences, news


def _stats_pair(league: dict, fixture: dict, as_of: date) -> tuple[dict, dict]:
    home = team_stats(league, fixture["home"]["id"], as_of)
    away = team_stats(league, fixture["away"]["id"], as_of)
    home["venue_form"] = [m for m in home["history"] if m["venue"] == "H"][:5]
    away["venue_form"] = [m for m in away["history"] if m["venue"] == "A"][:5]
    return home, away


def stats_bundle(league: dict, fixture: dict, as_of: date) -> dict:
    home, away = _stats_pair(league, fixture, as_of)
    absences, _ = absences_and_news(fixture)
    return {
        "home": home, "away": away,
        "h2h": h2h(league, fixture["home"]["id"], fixture["away"]["id"], as_of),
        "injuries": absences,
        "source": "demo",
    }


# ---- Oranlar ----------------------------------------------------------------

def fixture_odds(league: dict, fixture: dict, as_of: date) -> dict:
    """Bahisçi fiyatı: gerçek güç + kamuya açık istatistiklerin karışımı (verimli piyasa) + gürültü."""
    rng = _rng("odds", fixture["id"])
    h, a = _team_by_id(league, fixture["home"]["id"]), _team_by_id(league, fixture["away"]["id"])
    th, ta = true_lambdas(league, h["rating"], a["rating"])
    xg = expected_goals(**dict(zip(("home", "away"), _stats_pair(league, fixture, as_of))), league=league)
    # Piyasa kadro haberlerini kısmen fiyatlar (etkinin ~yarısı)
    absences, news = absences_and_news(fixture)
    mult = absence_multipliers(absences + news)
    lh = (0.2 * th + 0.8 * xg["lambda_home"]) * mult["home"] ** 0.5 * rng.gauss(1.0, 0.05)
    la = (0.2 * ta + 0.8 * xg["lambda_away"]) * mult["away"] ** 0.5 * rng.gauss(1.0, 0.05)
    m = score_matrix(max(0.2, lh), max(0.2, la))
    margin = 0.045 + rng.random() * 0.03
    base = {}
    for k in ("1", "X", "2", "O1.5", "U1.5", "O2.5", "U2.5", "O3.5", "U3.5", "BTTS_Y", "BTTS_N"):
        p = prob(m, BASE[k].predicate)
        base[k] = round(max(1.02, 1.0 / (p * (1 + margin)) * rng.gauss(1.0, 0.025)), 2)
    return {"base": base, "bookmakers": rng.randint(6, 14), "source": "demo"}


def league_odds(league: dict, fixtures: list[dict], as_of: date) -> dict[str, dict]:
    return {str(f["id"]): fixture_odds(league, f, as_of) for f in fixtures}
