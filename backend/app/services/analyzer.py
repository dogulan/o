"""Hibrit Analiz Motoru (Matematik + AI).

Adım 1  Poisson & Form hesabı (engine.model)
Adım 2  Risk profili filtreleme (engine.risk)
Adım 3  Gemini sentezi: Google Search Grounding ile son 48 saat haberleri + structured JSON
        (demo modunda / anahtar yoksa kural tabanlı sentez + örnek haber revizyonu)
Sonuç   analysis_cache'e match_id + risk_mode anahtarıyla 4 saat yazılır.
"""
from __future__ import annotations

import logging
from datetime import datetime, timedelta

from .. import cache
from ..config import get_settings
from ..database import AnalysisCache
from ..engine.markets import ALL_MARKETS
from ..engine.model import absence_multipliers, run_model
from ..engine.risk import MODES, confidence, risk_level, select
from ..leagues import LEAGUES_BY_ID
from . import data, mock, synthesis
from .gemini import GeminiClient
from .normalize import ProviderError, fold

log = logging.getLogger("analyzer")

GROUP_ORDER = ["Maç Sonucu", "Çifte Şans", "Alt / Üst", "Karşılıklı Gol", "Kombine"]
KEY_ORDER = list(ALL_MARKETS)
MAIN_KEYS = ["1", "X", "2", "1X", "X2", "O1.5", "O2.5", "U2.5", "BTTS_Y", "BTTS_N"]


class NotFound(Exception):
    pass


def analysis_key(fixture_id: int, mode: str) -> str:
    return f"{data.prefix()}:analysis:{fixture_id}:{mode}"


def analysis_status(fixture_ids: list[int]) -> dict[int, dict[str, bool]]:
    keys = {analysis_key(fid, m): (fid, m) for fid in fixture_ids for m in MODES}
    found = cache.existing_keys(AnalysisCache, keys)
    out = {fid: {m: False for m in MODES} for fid in fixture_ids}
    for k in found:
        fid, m = keys[k]
        out[fid][m] = True
    return out


# ---- Gemini prompt'ları -----------------------------------------------------

def _kickoff_text(fixture: dict) -> str:
    return datetime.fromisoformat(fixture["kickoff"]).strftime("%d.%m.%Y %H:%M")


def news_prompt(fixture: dict) -> str:
    s = get_settings()
    lg = fixture["league"]
    return (
        f"Sen bir futbol veri muhabirisin. {_kickoff_text(fixture)} ({s.TIMEZONE}) tarihinde oynanacak "
        f"{lg['country']} {lg['name']} maçı **{fixture['home']['name']} - {fixture['away']['name']}** için Google araması yap.\n"
        f"Bugünün tarihi: {s.today().isoformat()}. Yalnızca SON 48 SAATTE yayımlanmış haberleri dikkate al:\n"
        "- Sakat ve cezalı oyuncular (isim, pozisyon, ilk 11 oyuncusu mu)\n"
        "- Muhtemel ilk 11, kadro dışı kalanlar, rotasyon\n"
        "- Teknik direktör açıklamaları veya teknik direktör değişikliği\n"
        "- Motivasyon / yorgunluk (Avrupa kupası, derbi, fikstür yoğunluğu)\n"
        "Yanıtı Türkçe ve madde madde ver. Her madde formatı: [Takım] Bilgi — Etki: yüksek/orta/düşük. "
        "Doğrulanamayan söylentileri 'söylenti' olarak işaretle. Hiç kritik haber yoksa 'Kritik haber bulunamadı' yaz."
    )


def _cand_line(c: dict, in_band: bool) -> str:
    s = c["support"]
    return (f'- "{c["label"]}" | oran {c["odds"]:.2f} ({c["odds_source"]}) | model %{c["p"] * 100:.1f} | '
            f'value {c["edge"] * 100:+.1f}% | form desteği {s["form_hits"]}/{s["form_n"]}, H2H {s["h2h_hits"]}/{s["h2h_n"]} | '
            f'mod bandında: {"evet" if in_band else "hayır"}')


def analysis_prompt(fixture: dict, mode: str, model: dict, selection: dict, stats: dict,
                    news: dict | None) -> str:
    cfg = MODES[mode]
    ranked = selection["ranked"]
    band_keys = {c["key"] for c in ranked if not c.get("outside_band")}
    shown = ranked[:8] + [c for c in model["candidates"] if c["key"] in ("1", "X", "2", "O2.5", "BTTS_Y")
                          and c["key"] not in {r["key"] for r in ranked[:8]}]
    lines = "\n".join(_cand_line(c, c["key"] in band_keys) for c in shown)
    p = model["probs"]
    xg = model["xg"]
    inj = stats.get("injuries") or []
    inj_text = "\n".join(f"- {synthesis.format_absence(a)}" for a in inj) or "- API'de kayıtlı sakatlık yok"
    hs, as_ = stats["home"], stats["away"]
    if mode == "balanced":
        rules = ("Hedef oran 1.45–1.85 (esnek tavan 1.95). Model olasılığı %62+ olan, düşük varyanslı ve istatistikle "
                 "güçlü desteklenen tahmin seç. 1.20 altı anlamsız oranlardan kaçın.")
    else:
        rules = ("Hedef oran 2.30–4.50. Rastgele sürpriz değil; Model Olasılığı × Oran > 1.05 (pozitif value) şartını "
                 "sağlayan, istatistik/haberle desteklenen kombo veya sürpriz seçenek seç.")
    news_text = (news or {}).get("text") or "Haber araması yapılamadı."
    return f"""Sen kıdemli bir spor veri analistisin. Matematiksel model, piyasa oranları ve güncel haberleri sentezleyerek
risk moduna uygun TEK ana tahmin ve 2 alternatif belirle.

MAÇ: {fixture['league']['country']} {fixture['league']['name']} — {fixture['home']['name']} vs {fixture['away']['name']} ({_kickoff_text(fixture)})
RİSK MODU: {cfg['label']} — {rules}

POISSON MODELİ (sezon %40 + son 5 iç/dış saha formu %60):
- λ ev = {model['lambda_home']:.2f}, λ deplasman = {model['lambda_away']:.2f}, sezon/form tutarlılığı = %{xg['consistency'] * 100:.0f}
- MS1 %{p['1'] * 100:.1f} | X %{p['X'] * 100:.1f} | MS2 %{p['2'] * 100:.1f} | 1.5 Üst %{p['O1.5'] * 100:.1f} | 2.5 Üst %{p['O2.5'] * 100:.1f} | KG Var %{p['BTTS_Y'] * 100:.1f}
- Form: {hs['team']['name']} {hs.get('form_string') or '-'} | {as_['team']['name']} {as_.get('form_string') or '-'} (G=W, B=D, M=L; en yeni solda)

ADAY TAHMİNLER (yalnızca bunlardan seç, etiketi AYNEN yaz):
{lines}

API SAKATLIK/CEZA LİSTESİ:
{inj_text}

GÜNCEL HABERLER (Google araması, son 48 saat):
{news_text}

KURALLAR:
1. primary_pick ve alternatives[].pick yalnızca aday listesindeki etiketlerden biri olmalı; primary_pick "mod bandında: evet" olan bir aday olmalı.
2. Kritik eksikler (ilk 11 forvet, kaleci, stoper vb.) tahmini olumsuz etkiliyorsa adjusted_probability'yi düşür
   (model olasılığından en fazla 15 puan sapma) ve güven skorunu revize et; gerekirse başka bir adaya geç.
3. confidence_score 1.0–10.0 arası olmalı. Asla "%100", "kesin", "garanti" gibi ifadeler kullanma.
4. value_edge_percent = (adjusted_probability × odds − 1) × 100. odds alanına aday listesindeki oranı yaz.
5. reasoning_bullets: 3–5 madde, somut sayılarla (λ, olasılık, form, H2H, haber).
6. key_absences: sakat/cezalı ve kritik kadro notları ("Takım: Oyuncu — durum" formatında). Yoksa boş liste.
7. risk_warnings: tahmini bozabilecek 2–5 risk faktörü.
8. alternatives: tam 2 adet, ana tahminden farklı.
9. news_summary: haberlerden 2–5 maddelik kısa özet.
Tüm metinler Türkçe olmalı."""


# ---- Gemini çıktısını doğrulama / normalize etme ---------------------------

def _norm_label(s: str) -> str:
    return " ".join(fold(s or "").replace('"', "").split())


def _clamp(x, lo, hi, default):
    try:
        return max(lo, min(hi, float(x)))
    except (TypeError, ValueError):
        return default


def postprocess_gemini(g: dict, mode: str, model: dict, selection: dict, fixture: dict,
                       stats: dict, rule_based: dict) -> tuple[dict, dict]:
    by_label = {_norm_label(c["label"]): c for c in model["candidates"]}
    ranked = selection["ranked"]
    band_keys = {c["key"] for c in ranked if not c.get("outside_band")}
    pick = by_label.get(_norm_label(g.get("primary_pick", "")))
    if pick is None:
        raise ValueError("AI ana tahmini aday listesinde değil")
    if band_keys and pick["key"] not in band_keys:
        raise ValueError("AI ana tahmini risk modu bandının dışında")

    consistency = model["xg"]["consistency"]
    adj_p = _clamp(g.get("adjusted_probability"), max(0.01, pick["p"] - 0.15), min(0.99, pick["p"] + 0.10), pick["p"])
    odds = pick["odds"]
    engine_conf = confidence(mode, {**pick, "p": adj_p, "edge": adj_p * odds - 1}, consistency)
    conf = _clamp(g.get("confidence_score"), 1.0, 9.5, engine_conf)
    rl = g.get("risk_level") if g.get("risk_level") in ("Düşük", "Orta", "Yüksek") else risk_level(adj_p)

    alts, used = [], {pick["key"]}
    for a in g.get("alternatives") or []:
        c = by_label.get(_norm_label(a.get("pick", "")))
        if not c or c["key"] in used:
            continue
        used.add(c["key"])
        alts.append({
            "pick": c["label"], "odds": c["odds"],
            "confidence_score": _clamp(a.get("confidence_score"), 1.0, 9.5, confidence(mode, c, consistency)),
            "short_reason": synthesis.sanitize(a.get("short_reason") or synthesis.alternative_entry(
                {**c, "confidence_score": 5.0})["short_reason"]),
        })
        if len(alts) == 2:
            break
    for c in ranked:
        if len(alts) == 2:
            break
        if c["key"] not in used:
            used.add(c["key"])
            alts.append(synthesis.alternative_entry(c))

    bullets = [synthesis.sanitize(b) for b in (g.get("reasoning_bullets") or []) if str(b).strip()][:5]
    for b in rule_based["reasoning_bullets"]:
        if len(bullets) >= 3:
            break
        bullets.append(b)

    absences = [synthesis.sanitize(x) for x in (g.get("key_absences") or []) if str(x).strip()][:8]
    if not absences:
        absences = [synthesis.format_absence(a) for a in stats.get("injuries") or []][:8]

    warnings = [synthesis.sanitize(x) for x in (g.get("risk_warnings") or []) if str(x).strip()]
    warnings = list(dict.fromkeys(selection["notes"] + warnings))
    if pick["odds_source"] == "estimated":
        warnings.append("Bu seçenek için piyasada oran bulunamadı; oran modelden tahmin edildi.")
    if not warnings:
        warnings = rule_based["risk_warnings"]

    analysis = {
        "primary_pick": pick["label"],
        "market": synthesis.sanitize(g.get("market") or synthesis.market_name(pick)),
        "odds": odds,
        "confidence_score": round(conf, 1),
        "risk_level": rl,
        "value_edge_percent": round((adj_p * odds - 1) * 100, 1),
        "reasoning_bullets": bullets,
        "key_absences": absences,
        "risk_warnings": warnings[:6],
        "alternatives": alts,
    }
    extra = {"adjusted_probability": round(adj_p, 4), "pick": pick,
             "news_summary": [synthesis.sanitize(x) for x in (g.get("news_summary") or [])][:5]}
    return analysis, extra


# ---- Ana akış ---------------------------------------------------------------

def _market_rows(candidates: list[dict], band_keys: set[str]) -> list[dict]:
    rows = [{
        "key": c["key"], "label": c["label"], "group": c["group"], "p": c["p"], "odds": c["odds"],
        "odds_source": c["odds_source"], "implied": c["implied"], "edge": c["edge"],
        "support": c["support"], "in_band": c["key"] in band_keys,
    } for c in candidates]
    rows.sort(key=lambda r: (GROUP_ORDER.index(r["group"]), KEY_ORDER.index(r["key"])))
    return rows


def _pick_meta(label: str, model: dict, p_final: float | None = None) -> dict | None:
    c = next((c for c in model["candidates"] if c["label"] == label), None)
    if not c:
        return None
    return {"key": c["key"], "label": c["label"], "market": c["group"], "odds": c["odds"],
            "odds_source": c["odds_source"], "p_model": c["p"],
            "p_final": round(p_final if p_final is not None else c["p"], 4), "support": c["support"]}


async def analyze(fixture_id: int, mode: str, refresh: bool = False) -> dict:
    if mode not in MODES:
        raise ValueError(f"Geçersiz risk modu: {mode}")
    s = get_settings()
    key = analysis_key(fixture_id, mode)
    if not refresh and (hit := cache.get(AnalysisCache, key)):
        out = hit.data
        out["meta"]["cached"] = True
        return out

    async with cache.key_lock(key):
        if not refresh and (hit := cache.get(AnalysisCache, key)):
            out = hit.data
            out["meta"]["cached"] = True
            return out

        fixture = await data.find_fixture(fixture_id)
        if fixture is None:
            raise NotFound(f"Maç bulunamadı: {fixture_id}")
        league = LEAGUES_BY_ID[fixture["league_id"]]
        warnings: list[str] = []

        stats, stats_meta = await data.stats_bundle(fixture)
        if stats_meta.get("stale"):
            warnings.append("İstatistik servisi yanıt vermedi; son önbellek verisi kullanıldı.")
        warnings += [f"Kısmi istatistik: {w}" for w in stats.get("warnings", [])][:2]
        odds = await data.odds_for_fixture(fixture)
        base_odds = (odds or {}).get("base")

        # Adım 1: Poisson & form
        model_base = run_model(league, stats, base_odds)
        news_block = {"provider": "none", "summary": [], "sources": [], "queries": []}
        ai_engine = "rule-based"
        extra = None

        if s.demo:
            # Demo: örnek kadro/gündem haberleriyle olasılık revizyonu simülasyonu
            absences = stats.get("injuries") or []
            _, news_items = mock.absences_and_news(fixture)
            mult = absence_multipliers(absences + news_items)
            model_final = run_model(league, stats, base_odds, mult)
            selection = select(mode, model_final["candidates"], model_final["xg"]["consistency"])
            analysis = synthesis.build(fixture, mode, selection, model_base, model_final, stats, absences,
                                       revised=True, extra_warnings=warnings)
            news_block = {
                "provider": "demo",
                "summary": [n["text"] for n in news_items] + [synthesis.format_absence(a) for a in absences],
                "sources": [], "queries": [],
            }
            ai_engine = "demo-synthesis"
        else:
            model_final = model_base
            selection = select(mode, model_final["candidates"], model_final["xg"]["consistency"])
            absences = stats.get("injuries") or []
            rule_based = synthesis.build(fixture, mode, selection, model_base, model_final, stats, absences,
                                         revised=False, extra_warnings=warnings)
            analysis = rule_based
            if s.gemini_live:
                gem = GeminiClient(s)
                news = None
                try:
                    news = await gem.grounded_news(news_prompt(fixture))
                    news_block = {"provider": "gemini", "summary": [], "sources": news["sources"],
                                  "queries": news["queries"], "raw": news["text"]}
                except ProviderError as e:
                    log.warning("gemini news: %s", e)
                    warnings.append("Canlı haber araması başarısız oldu; yalnızca API sakatlık verisi kullanıldı.")
                try:
                    g = await gem.structured_analysis(analysis_prompt(fixture, mode, model_final, selection, stats, news))
                    analysis, extra = postprocess_gemini(g, mode, model_final, selection, fixture, stats, rule_based)
                    ai_engine = s.GEMINI_MODEL
                    news_block["summary"] = extra["news_summary"]
                except (ProviderError, ValueError) as e:
                    log.warning("gemini analysis: %s", e)
                    analysis = synthesis.build(
                        fixture, mode, selection, model_base, model_final, stats, absences, revised=False,
                        extra_warnings=warnings + [f"AI sentezi kullanılamadı ({str(e)[:80]}); matematiksel motor tercihi gösteriliyor."],
                    )
            else:
                analysis["risk_warnings"] = (["Gemini API anahtarı tanımlı değil; canlı haber kontrolü yapılmadı."]
                                             + analysis["risk_warnings"])[:6]
                news_block["summary"] = [synthesis.format_absence(a) for a in absences]

        band_keys = {c["key"] for c in selection["ranked"] if not c.get("outside_band")}
        p_final = extra["adjusted_probability"] if extra else None
        now = s.now()
        result = {
            "match": fixture,
            "mode": synthesis.mode_info(mode),
            "analysis": analysis,
            "picks": {
                "primary": _pick_meta(analysis["primary_pick"], model_final, p_final),
                "alternatives": [m for a in analysis["alternatives"] if (m := _pick_meta(a["pick"], model_final))],
            },
            "model": {
                "lambda_home": model_final["lambda_home"], "lambda_away": model_final["lambda_away"],
                "base_lambda_home": model_base["lambda_home"], "base_lambda_away": model_base["lambda_away"],
                "multipliers": model_final["multipliers"],
                "consistency": model_final["xg"]["consistency"],
                "weights": model_final["xg"]["weights"], "league_avg": model_final["xg"]["league_avg"],
                "breakdown": model_final["xg"]["breakdown"],
                "probabilities": {k: model_final["probs"][k] for k in MAIN_KEYS},
                "base_probabilities": {k: model_base["probs"][k] for k in MAIN_KEYS},
                "top_scores": model_final["top_scores"],
                "matrix": model_final["display_matrix"],
            },
            "markets": _market_rows(model_final["candidates"], band_keys),
            "odds": {"available": bool(base_odds), "bookmakers": (odds or {}).get("bookmakers", 0),
                     "source": (odds or {}).get("source", "estimated")},
            "stats": {k: stats[k] for k in ("home", "away", "h2h")},
            "news": news_block,
            "meta": {
                "source": data.prefix(), "ai_engine": ai_engine, "cached": False, "fallback": selection["fallback"],
                "generated_at": now.isoformat(timespec="seconds"),
                "expires_at": (now + timedelta(hours=s.ANALYSIS_TTL_HOURS)).isoformat(timespec="seconds"),
                "warnings": warnings,
            },
        }
        cache.put(AnalysisCache, key, result, ttl=timedelta(hours=s.ANALYSIS_TTL_HOURS), source=data.prefix())
        return result
