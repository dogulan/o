"""Bahis piyasaları: olasılık, oran (piyasa / türetilmiş / tahmini) ve istatistik desteği."""
from __future__ import annotations

from dataclasses import dataclass, field
from typing import Callable

from .poisson import prob

Pred = Callable[[int, int], bool]

# Piyasada oranı bulunmayan seçenekler için varsayılan bahisçi marjı
ESTIMATED_MARGIN = 0.07


@dataclass(frozen=True)
class Market:
    key: str
    label: str
    group: str
    predicate: Pred
    components: tuple[str, ...] = field(default_factory=tuple)  # kombine piyasalar için
    kind: str = "base"  # base | double | combo


BASE = {
    "1":      Market("1", "MS 1", "Maç Sonucu", lambda h, a: h > a),
    "X":      Market("X", "MS X", "Maç Sonucu", lambda h, a: h == a),
    "2":      Market("2", "MS 2", "Maç Sonucu", lambda h, a: h < a),
    "O1.5":   Market("O1.5", "1.5 Üst", "Alt / Üst", lambda h, a: h + a >= 2),
    "U1.5":   Market("U1.5", "1.5 Alt", "Alt / Üst", lambda h, a: h + a <= 1),
    "O2.5":   Market("O2.5", "2.5 Üst", "Alt / Üst", lambda h, a: h + a >= 3),
    "U2.5":   Market("U2.5", "2.5 Alt", "Alt / Üst", lambda h, a: h + a <= 2),
    "O3.5":   Market("O3.5", "3.5 Üst", "Alt / Üst", lambda h, a: h + a >= 4),
    "U3.5":   Market("U3.5", "3.5 Alt", "Alt / Üst", lambda h, a: h + a <= 3),
    "BTTS_Y": Market("BTTS_Y", "KG Var", "Karşılıklı Gol", lambda h, a: h > 0 and a > 0),
    "BTTS_N": Market("BTTS_N", "KG Yok", "Karşılıklı Gol", lambda h, a: h == 0 or a == 0),
}

DOUBLE = {
    "1X": Market("1X", "Çifte Şans 1X", "Çifte Şans", lambda h, a: h >= a, ("1", "X"), "double"),
    "X2": Market("X2", "Çifte Şans X2", "Çifte Şans", lambda h, a: h <= a, ("X", "2"), "double"),
    "12": Market("12", "Çifte Şans 12", "Çifte Şans", lambda h, a: h != a, ("1", "2"), "double"),
}


def _combo(k1: str, k2: str, label: str) -> Market:
    m1 = BASE.get(k1) or DOUBLE[k1]
    m2 = BASE.get(k2) or DOUBLE[k2]
    return Market(
        f"{k1}&{k2}", label, "Kombine",
        lambda h, a, p1=m1.predicate, p2=m2.predicate: p1(h, a) and p2(h, a),
        (k1, k2), "combo",
    )


COMBO = {
    m.key: m for m in [
        _combo("1X", "O1.5", "1X ve 1.5 Üst"),
        _combo("X2", "O1.5", "X2 ve 1.5 Üst"),
        _combo("1", "O1.5", "MS 1 ve 1.5 Üst"),
        _combo("2", "O1.5", "MS 2 ve 1.5 Üst"),
        _combo("1X", "U3.5", "1X ve 3.5 Alt"),
        _combo("X2", "U3.5", "X2 ve 3.5 Alt"),
        _combo("1", "BTTS_Y", "MS 1 ve KG Var"),
        _combo("2", "BTTS_Y", "MS 2 ve KG Var"),
        _combo("1", "O2.5", "MS 1 ve 2.5 Üst"),
        _combo("2", "O2.5", "MS 2 ve 2.5 Üst"),
        _combo("BTTS_Y", "O2.5", "KG Var ve 2.5 Üst"),
        _combo("X", "BTTS_Y", "MS X ve KG Var"),
    ]
}

ALL_MARKETS: dict[str, Market] = {**BASE, **DOUBLE, **COMBO}


def market_probabilities(matrix: list[list[float]]) -> dict[str, float]:
    return {k: round(prob(matrix, m.predicate), 4) for k, m in ALL_MARKETS.items()}


# ---- Oran inşası ------------------------------------------------------------

def build_odds(base_odds: dict[str, float] | None, probs: dict[str, float]) -> dict[str, dict]:
    """Her piyasa için oran ve kaynağını hesaplar.

    - market: bahis şirketlerinden doğrudan gelen ortalama oran
    - derived: piyasa oranlarından türetilen (çifte şans, piyasa bileşenli kombine)
    - estimated: piyasada yoksa model olasılığı + varsayılan marj ile tahmini oran
    """
    base_odds = base_odds or {}
    implied: dict[str, tuple[float, str]] = {}

    for k in BASE:
        o = base_odds.get(k)
        if o and o > 1.0:
            implied[k] = (1.0 / o, "market")
        else:
            implied[k] = (min(0.97, probs[k] * (1 + ESTIMATED_MARGIN)), "estimated")

    for k, m in DOUBLE.items():
        (i1, s1), (i2, s2) = implied[m.components[0]], implied[m.components[1]]
        src = "derived" if s1 == s2 == "market" else "estimated"
        implied[k] = (min(0.97, i1 + i2), src)

    for k, m in COMBO.items():
        c1, c2 = m.components
        (i1, s1), (i2, s2) = implied[c1], implied[c2]
        p1, p2 = probs[c1], probs[c2]
        corr = probs[k] / (p1 * p2) if p1 * p2 > 0 else 1.0
        src = "derived" if s1 != "estimated" and s2 != "estimated" else "estimated"
        implied[k] = (min(0.97, i1 * i2 * corr), src)

    out = {}
    for k, (imp, src) in implied.items():
        if k in base_odds and src == "market":
            odds = round(base_odds[k], 2)
        else:
            odds = round(max(1.01, 1.0 / imp), 2) if imp > 0 else 50.0
        out[k] = {"odds": odds, "source": src, "implied": round(1.0 / odds, 4)}
    return out


# ---- İstatistik desteği (son maçlarda tutma oranı) ------------------------

def support_for(market: Market, home_form: list[dict], away_form: list[dict],
                h2h: list[dict], home_name: str) -> dict:
    """Ev sahibinin son iç saha + deplasmanın son dış saha maçlarında ve H2H'de
    bu tahminin kaç kez tuttuğunu hesaplar (ev sahibi perspektifinden)."""
    form_hits, form_n = 0, 0
    for m in home_form:  # ev sahibi iç saha: gf=ev golü
        form_n += 1
        form_hits += market.predicate(m["gf"], m["ga"])
    for m in away_form:  # deplasman dış saha: gf=deplasman golü
        form_n += 1
        form_hits += market.predicate(m["ga"], m["gf"])

    h2h_hits, h2h_n = 0, 0
    for g in h2h:
        if g.get("home_goals") is None:
            continue
        h2h_n += 1
        if g["home"] == home_name:
            h2h_hits += market.predicate(g["home_goals"], g["away_goals"])
        else:
            h2h_hits += market.predicate(g["away_goals"], g["home_goals"])

    form_rate = form_hits / form_n if form_n else 0.5
    h2h_rate = h2h_hits / h2h_n if h2h_n else None
    rate = form_rate if h2h_rate is None else 0.75 * form_rate + 0.25 * h2h_rate
    return {
        "rate": round(rate, 3),
        "form_hits": form_hits, "form_n": form_n,
        "h2h_hits": h2h_hits, "h2h_n": h2h_n,
    }
