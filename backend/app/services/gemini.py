"""Google Gemini istemcisi (REST).

İki aşamalı çağrı:
 1) Google Search Grounding ile maç öncesi son 48 saatin sakatlık / cezalı / kadro /
    teknik direktör haberleri (kaynak bağlantılarıyla).
 2) Structured JSON Output (responseSchema) ile zorunlu şemada analiz sentezi.

`gemini-2.5-flash` modelinde arama aracı ile JSON mime tipi aynı çağrıda
birlikte desteklenmediği için iki ayrı istek yapılır.
"""
from __future__ import annotations

import json

import httpx

from .. import cache
from ..config import Settings
from .normalize import ProviderError

ANALYSIS_SCHEMA = {
    "type": "OBJECT",
    "properties": {
        "primary_pick": {"type": "STRING"},
        "market": {"type": "STRING"},
        "odds": {"type": "NUMBER"},
        "confidence_score": {"type": "NUMBER"},
        "risk_level": {"type": "STRING", "enum": ["Düşük", "Orta", "Yüksek"]},
        "value_edge_percent": {"type": "NUMBER"},
        "reasoning_bullets": {"type": "ARRAY", "items": {"type": "STRING"}},
        "key_absences": {"type": "ARRAY", "items": {"type": "STRING"}},
        "risk_warnings": {"type": "ARRAY", "items": {"type": "STRING"}},
        "alternatives": {
            "type": "ARRAY",
            "items": {
                "type": "OBJECT",
                "properties": {
                    "pick": {"type": "STRING"},
                    "odds": {"type": "NUMBER"},
                    "confidence_score": {"type": "NUMBER"},
                    "short_reason": {"type": "STRING"},
                },
                "required": ["pick", "odds", "confidence_score", "short_reason"],
            },
        },
        # Yardımcı alanlar (sunucu tarafında ayrıştırılır, nihai şemaya girmez)
        "adjusted_probability": {"type": "NUMBER"},
        "news_summary": {"type": "ARRAY", "items": {"type": "STRING"}},
    },
    "required": [
        "primary_pick", "market", "odds", "confidence_score", "risk_level", "value_edge_percent",
        "reasoning_bullets", "key_absences", "risk_warnings", "alternatives", "adjusted_probability",
    ],
    "propertyOrdering": [
        "primary_pick", "market", "odds", "confidence_score", "risk_level", "value_edge_percent",
        "reasoning_bullets", "key_absences", "risk_warnings", "alternatives",
        "adjusted_probability", "news_summary",
    ],
}


class GeminiClient:
    service = "gemini"

    def __init__(self, settings: Settings):
        self.s = settings

    async def _generate(self, body: dict, label: str) -> dict:
        url = f"{self.s.GEMINI_BASE_URL.rstrip('/')}/models/{self.s.GEMINI_MODEL}:generateContent"
        headers = {"x-goog-api-key": self.s.GEMINI_API_KEY, "Content-Type": "application/json"}
        try:
            async with httpx.AsyncClient() as c:
                r = await c.post(url, json=body, headers=headers, timeout=max(60, self.s.HTTP_TIMEOUT_SECONDS))
        except httpx.HTTPError as e:
            cache.log_call(self.service, label, 0, f"network: {e.__class__.__name__}")
            raise ProviderError(f"Gemini bağlantı hatası: {e}") from e
        cache.log_call(self.service, label, r.status_code, self.s.GEMINI_MODEL)
        if r.status_code != 200:
            raise ProviderError(f"Gemini HTTP {r.status_code}: {r.text[:300]}")
        data = r.json()
        if not data.get("candidates"):
            raise ProviderError(f"Gemini boş yanıt: {json.dumps(data)[:300]}")
        return data

    @staticmethod
    def _text(data: dict) -> str:
        parts = ((data["candidates"][0].get("content") or {}).get("parts")) or []
        return "".join(p.get("text", "") for p in parts if not p.get("thought"))

    async def grounded_news(self, prompt: str) -> dict:
        data = await self._generate({
            "contents": [{"role": "user", "parts": [{"text": prompt}]}],
            "tools": [{"google_search": {}}],
            "generationConfig": {"temperature": 0.2},
        }, "news:google_search")
        meta = data["candidates"][0].get("groundingMetadata") or {}
        sources, seen = [], set()
        for ch in meta.get("groundingChunks") or []:
            web = ch.get("web") or {}
            if web.get("uri") and web["uri"] not in seen:
                seen.add(web["uri"])
                sources.append({"title": web.get("title") or web["uri"], "uri": web["uri"]})
        return {"text": self._text(data).strip(), "sources": sources[:8],
                "queries": meta.get("webSearchQueries") or []}

    async def structured_analysis(self, prompt: str) -> dict:
        data = await self._generate({
            "contents": [{"role": "user", "parts": [{"text": prompt}]}],
            "generationConfig": {
                "temperature": 0.3,
                "responseMimeType": "application/json",
                "responseSchema": ANALYSIS_SCHEMA,
            },
        }, "analysis:structured")
        text = self._text(data).strip()
        if text.startswith("```"):
            text = text.strip("`").removeprefix("json").strip()
        try:
            return json.loads(text)
        except json.JSONDecodeError as e:
            raise ProviderError(f"Gemini JSON çözümlenemedi: {text[:200]}") from e
