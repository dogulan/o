# ⚽ Haftalık Maç & Kupon Analiz

10 Avrupa liginin haftalık maçlarını tek ekranda listeleyen; bir maça tıklandığında **Poisson + form istatistiği**, **bahis oranları** ve **canlı internet aramasıyla (Gemini + Google Search)** desteklenen hibrit analiz üreten ve seçilen tahminleri **kupon sepetinde** toplayan web uygulaması.

> API anahtarı olmadan da eksiksiz çalışır: **Demo modu** 10 lig için gerçekçi örnek fikstür, istatistik, oran ve analiz üretir.

---

## 🚀 Hızlı Başlangıç (tek komut)

**Gereksinimler:** Python 3.10+ ve Node.js 18+

```bash
python run.py
```

Bu komut sırasıyla:
1. `.env` yoksa `.env.example`'dan oluşturur (varsayılan `DEMO_MODE=true`),
2. `backend/.venv` sanal ortamını kurar ve Python bağımlılıklarını yükler,
3. `frontend/` için `npm install` çalıştırır,
4. Backend'i (**http://localhost:8000**, API dokümanı `/docs`) ve frontend'i (**http://localhost:5173**) birlikte başlatır.

Tarayıcıda **http://localhost:5173** adresini açın. Durdurmak için `Ctrl+C`.

| Komut | Açıklama |
|---|---|
| `python run.py` | Geliştirme modu (backend otomatik yenileme + Vite HMR) |
| `python run.py --prod` | Frontend'i derler, her şeyi **tek porttan** (`:8000`) servis eder |
| `python run.py --lan` | Aynı Wi-Fi'daki telefon/tabletten erişim (`http://<bilgisayar-ip>:5173`) |
| `python run.py --test` | Backend testlerini çalıştırır |
| `python run.py --setup` | Sadece bağımlılıkları kurar |

macOS/Linux'ta `./start.sh`, Windows'ta `start.bat` aynı işi yapar (Windows'ta `python` yerine `py` gerekebilir).

<details>
<summary>Manuel kurulum (run.py kullanmadan)</summary>

```bash
cp .env.example .env

# Backend
cd backend
python -m venv .venv
source .venv/bin/activate          # Windows: .venv\Scripts\activate
pip install -r requirements.txt
uvicorn app.main:app --reload --port 8000

# Frontend (ayrı terminal)
cd frontend
npm install
npm run dev
```
</details>

### 📱 Kurulumsuz demo (tek HTML dosyası)

`demo/mac-kupon-analiz.html` sunucu ve kurulum gerektirmez: dosyayı telefonda veya bilgisayarda tarayıcıyla açmanız yeterli. Demo motorunun (fikstür, Poisson, risk filtresi, analiz sentezi) tarayıcıda çalışan JavaScript karşılığını içerir. Canlı API ve Gemini kullanmaz. Yeniden üretmek için:

```bash
cd frontend && npm run build:standalone
```

---

## ☁️ Kalıcı Sürüm (Netlify)

Uygulama **https://mac-kupon-analiz.netlify.app** adresinde yayında. Bu sürümde bilgisayar açık olmak zorunda değil:

- Arayüz Netlify'dan servis edilir. `/api/*` uçları `netlify/functions/api.mjs` sunucusuz fonksiyonunda çalışır; bu fonksiyon FastAPI backend'in JS karşılığıdır.
- Önbellek kuralları Python sürümüyle aynıdır ve **Netlify Blobs**'ta tutulur. Oranlar yalnızca bir maç analiz edilirken o ligin tamamı için toplu çekilir; böylece The Odds API'nin aylık kotası korunur.
- **Erişim:** Netlify hesabıyla giriş (sitenin varsayılan ayarı) ve ilk açılışta oluşturulan **PIN**.
- **API anahtarları** uygulamadaki ⚙️ **Ayarlar** ekranından girilir. Sunucuda saklanır, tarayıcıya geri gönderilmez ve yeniden yayın gerektirmez. Netlify ortam değişkenleri (`API_FOOTBALL_KEY`, `ODDS_API_KEY`, `GEMINI_API_KEY`) tanımlıysa önceliklidir.
- API-Football anahtarı yoksa site demo veriyle çalışır.

Fonksiyon testi (sahte dış API + bellek içi Blobs): `node netlify/test/run.mjs`. Yerel önizleme: `node netlify/test/serve.mjs` → http://localhost:8888

## 🔑 Canlı Veriye Geçiş (yerel Python sürümü)

`.env` dosyasını düzenleyin:

```ini
DEMO_MODE=false
API_FOOTBALL_KEY=...   # https://dashboard.api-football.com  (ücretsiz: 100 istek/gün)
ODDS_API_KEY=...       # https://the-odds-api.com            (ücretsiz: 500 kredi/ay)
GEMINI_API_KEY=...     # https://aistudio.google.com/apikey
```

Servisler bağımsız olarak devreye girer:

| Durum | Fikstür & İstatistik | Oranlar | AI Analizi |
|---|---|---|---|
| `DEMO_MODE=true` veya `API_FOOTBALL_KEY` boş | Demo | Demo | Demo sentezi |
| Yalnızca `API_FOOTBALL_KEY` | Canlı | Modelden **tahmini** oran | Kural tabanlı sentez |
| + `ODDS_API_KEY` | Canlı | Canlı | Kural tabanlı sentez |
| + `GEMINI_API_KEY` | Canlı | Canlı | Gemini + Google Search |

Sağ üstteki rozet (DEMO VERİ / CANLI) hangi modda olduğunuzu gösterir. `GET /api/status` ile servis durumu ve günlük/aylık API çağrı sayıları görülebilir.

> **Not:** API-Football ücretsiz planı bazı sezonlara erişimi kısıtlayabilir; gerekirse `.env` içinde `FOOTBALL_SEASON` ile sezonu sabitleyin.

---

## 🧱 Teknoloji Yığını

- **Frontend:** React 18 (Vite) + Tailwind CSS — koyu tema, masaüstü + mobil/tablet, PWA (manifest + service worker)
- **Backend:** Python FastAPI + SQLite (SQLAlchemy ORM) akıllı önbellek
- **Veri & AI:** API-Football (fikstür/istatistik), The Odds API (oranlar), Google Gemini `gemini-2.5-flash` (Google Search Grounding + Structured JSON Output)

## 📁 Klasör Yapısı

```
.
├── run.py                      # Tek komutla kurulum + çalıştırma
├── .env.example                # Ortam değişkenleri şablonu
├── backend/
│   ├── requirements.txt
│   ├── app/
│   │   ├── main.py             # FastAPI uygulaması (+ derlenmiş frontend servisi)
│   │   ├── config.py           # .env ayarları, demo/canlı karar mantığı
│   │   ├── database.py         # SQLite tabloları: fixtures/stats/odds/analysis_cache, api_call_log
│   │   ├── cache.py            # TTL, stale-fallback, eşzamanlı istek kilidi
│   │   ├── leagues.py          # 10 lig (API-Football ID, Odds API anahtarı, lig gol ortalamaları)
│   │   ├── engine/
│   │   │   ├── poisson.py      # λ hesabı (sezon %40 + son 5 iç/dış saha %60), skor matrisi
│   │   │   ├── markets.py      # 26 piyasa, oran türetme, istatistik desteği (hit rate)
│   │   │   ├── model.py        # Motor: olasılık + oran + value + destek → aday listesi
│   │   │   └── risk.py         # balanced / high_odds filtreleri, güven skoru
│   │   ├── services/
│   │   │   ├── data.py         # Önbellek kuralları + mock/gerçek servis seçimi
│   │   │   ├── football_api.py # API-Football istemcisi
│   │   │   ├── odds_api.py     # The Odds API istemcisi
│   │   │   ├── gemini.py       # Gemini: arama (grounding) + JSON şemalı sentez
│   │   │   ├── analyzer.py     # Hibrit analiz orkestrasyonu + AI çıktı doğrulama
│   │   │   ├── synthesis.py    # Kural tabanlı sentez (demo + AI yedeği)
│   │   │   ├── mock.py         # Deterministik demo veri üreticisi
│   │   │   └── normalize.py    # Takım adı eşleştirme, durum etiketleri
│   │   └── routers/api.py      # REST uç noktaları
│   └── tests/                  # Motor, demo API ve canlı-mod simülasyon testleri
└── frontend/
    ├── public/                 # manifest.webmanifest, sw.js, icon.svg
    └── src/
        ├── App.jsx             # Yerleşim, filtreler, yönlendirme
        ├── context/CouponContext.jsx   # Kupon durumu (localStorage kalıcı)
        ├── lib/                # API istemcisi, biçimlendirme
        └── components/
            ├── FilterBar, MatchList, MatchCard, Flag, TeamBadge, Header
            ├── AnalysisView.jsx        # Maç analiz ekranı
            ├── CouponPanel.jsx         # Masaüstü sağ panel + mobil alt çekmece
            └── analysis/               # ModeToggle, DecisionCard, ConfidenceGauge, 4 sekme
```

---

## 🗄️ Kota Korumalı Önbellek

| Tablo | Anahtar | Kural |
|---|---|---|
| `fixtures_cache` | `{mod}:fixtures:{lig}:{gün}` | Lig başına **günde en fazla 1** çekim (gece yarısı yenilenir) |
| `stats_cache` | `{mod}:stats:{maç}` | Yalnızca maç analiz edilince (**lazy-load**), **6 saat** |
| `odds_cache` | `{mod}:odds:{lig}` | **Maç günlerinde** (önümüzdeki 48 saatte maçı olan ligler) toplu, **6 saat** |
| `analysis_cache` | `{mod}:analysis:{maç}:{risk_mode}` | **4 saat** |

- Aynı anahtar için eşzamanlı istekler kilitlenir → API bir kez çağrılır.
- Dış servis hata verirse süresi dolmuş son veri gösterilir (stale fallback).
- Her dış çağrı `api_call_log` tablosuna yazılır; kalan kota başlıklardan okunur.

**Örnek günlük tüketim:** 10 fikstür isteği + analiz edilen her maç için 6 istatistik isteği → ücretsiz API-Football planında ~15 maç/gün analiz edilebilir. Oranlar lig başına 6 saatte bir 2 kredi harcar.

---

## 🧠 Hibrit Analiz Motoru

1. **Poisson & Form (Python):** Her takım için hücum/savunma gücü = `%40 × sezon iç/dış saha ortalaması + %60 × son 5 iç/dış saha maçı`. Küçük örneklemlerde lig ortalamasına Bayesçi çekim uygulanır.
   `λ_ev = Ev hücum × Dep savunma zaafı / lig ev ort.` — skor matrisinden MS1, X, MS2, 1.5/2.5/3.5 Üst-Alt, KG Var/Yok, çifte şans ve 12 kombine piyasanın olasılıkları **tam korelasyonla** hesaplanır.
2. **Oranlar:** Piyasa oranı (bahisçi ortalaması) → yoksa piyasadan türetilmiş (çifte şans, kombine) → o da yoksa model + %7 marj ile **tahmini** oran (arayüzde etiketlenir).
3. **Risk Profili Filtreleme:**
   - `balanced` — oran 1.45–1.85 (esnek tavan 1.95), model olasılığı ≥ %62, 1.20 altı elenir; olasılık, istatistik desteği (son maçlarda tutma oranı) ve sezon/form tutarlılığına göre sıralanır.
   - `high_odds` — oran 2.30–4.50 ve **Olasılık × Oran > 1.05**; value, olasılık ve destek ile sıralanır.
   - Uygun aday yoksa kriterler esnetilir ve kullanıcı açıkça uyarılır ("pas geçmeyi düşünün").
4. **Gemini Sentezi:** (a) Google Search Grounding ile son 48 saatin sakatlık/cezalı/kadro/teknik direktör haberleri (kaynak linkleriyle), (b) Poisson yüzdeleri + oranlar + adaylar + haberlerle **JSON şemalı** analiz.
   **Güvenlik katmanı:** AI yalnızca aday listesinden ve mod bandından seçim yapabilir; oranı motor belirler (AI uyduramaz); revize olasılık model değerinden en fazla −15/+10 puan sapabilir; güven 1–10'a sıkıştırılır; "%100 / kesin / garanti" ifadeleri temizlenir. AI başarısız olursa kural tabanlı sentez devreye girer.

### Zorunlu JSON çıktısı (`analysis` alanı)

```json
{
  "primary_pick": "1X ve 1.5 Üst",
  "market": "Kombine (Sonuç + Gol)",
  "odds": 1.62,
  "confidence_score": 7.4,
  "risk_level": "Düşük",
  "value_edge_percent": 6.3,
  "reasoning_bullets": ["…", "…", "…"],
  "key_absences": ["Takım: Oyuncu — Sakat (…)"],
  "risk_warnings": ["…"],
  "alternatives": [
    {"pick": "…", "odds": 1.75, "confidence_score": 6.8, "short_reason": "…"},
    {"pick": "…", "odds": 1.58, "confidence_score": 6.5, "short_reason": "…"}
  ]
}
```

---

## 🔌 API Uç Noktaları

| Metot | Yol | Açıklama |
|---|---|---|
| GET | `/api/status` | Mod, servis durumu, API çağrı sayıları, önbellek istatistikleri |
| GET | `/api/leagues` | 10 lig |
| GET | `/api/fixtures?range=today\|tomorrow\|week&leagues=203,39&q=` | Maçlar + 1/X/2 önizleme oranları + analiz durumu |
| GET | `/api/matches/{id}` | Tek maç + oranlar |
| GET | `/api/matches/{id}/analysis?mode=balanced\|high_odds&refresh=false` | Hibrit analiz (analysis, picks, model, markets, stats, news, meta) |

Etkileşimli dokümantasyon: http://localhost:8000/docs

---

## 📱 Arayüz

- **Ana ekran:** bayraklı lig filtreleri (çoklu seçim), Bugün/Yarın/Bu Hafta, takım/lig araması, gün ve saate göre gruplu maç kartları (1/X/2 oranları, "Analiz hazır" rozeti).
- **Analiz ekranı:** Dengeli ↔ Yüksek Oran anahtarı, ana tahmin karar kartı, güven göstergesi, "Kupona Ekle", 4 sekme: *Analiz Özeti*, *İstatistik & Poisson* (λ dökümü, olasılık çubukları, skor matrisi ısı haritası, form, H2H), *Kadro & Gündem* (eksikler, haber özeti, kaynaklar), *Alternatif Tercihler* (2 alternatif + 26 piyasalık tablo).
- **Kupon sepeti:** masaüstünde sağ sabit panel, mobilde alt çekmece; tekli/toplam oran, kupon risk barı, ortalama güven, beklenen değer, bahis tutarına göre olası kazanç, tek tıkla silme/temizleme. Kupon tarayıcıda saklanır.
- **PWA:** `--prod` modunda "Ana ekrana ekle" ile uygulama gibi kurulabilir.

---

## 🧪 Testler

```bash
python run.py --test
```

Poisson/olasılık tutarlılığı, %40/%60 ağırlıklandırma, mod bant kuralları, oran türetme, takım adı eşleştirme, demo API uçtan uca akışı ve **canlı mod simülasyonu** (sahte API-Football/Odds/Gemini yanıtlarıyla önbellek kuralları, AI çıktı doğrulaması ve hata yedeği) test edilir.

---

## ⚠️ Sorumluluk Reddi

Bu uygulama istatistiksel model ve yapay zeka çıktıları üretir; **kesinlik içermez ve yatırım/bahis tavsiyesi değildir**. Demo modundaki skorlar, sakatlıklar ve haberler tamamen örnek veridir. Lütfen yasal yaş sınırına ve yerel mevzuata uyun, bütçenize uygun ve sorumlu şekilde oynayın.
