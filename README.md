# GlassShell

Windows 11 için **ultra hafif, açık kaynaklı cam (glassmorphism) arayüz paketi**:
Dinamik Çentik, Yüzen Dock ve Masaüstü Widget'ları.

- **Electron / Chromium / web motoru yok.** C# (.NET 8) + WPF; bulanıklığı Windows'un kendi kompozitörü (DWM) GPU'da yapar.
- **Hedef:** boşta %0,5'in altında CPU, 40–60 MB RAM.
- **Oyun modu:** tam ekran bir oyun/video açılınca bütün modüller uyur (pencereler gizlenir, zamanlayıcılar durur).

## Durum

| Faz | İçerik | Durum |
|---|---|---|
| 1 | Mimari, tam ekran (oyun modu) algılayıcı, **Dinamik Çentik** + SMTC medya oynatıcı, tepsi simgesi ve Ayarlar penceresi | ✅ |
| 2 | Yüzen hap Dock, sistem tepsisi özeti, Windows görev çubuğunu otomatik gizleme | ✅ |
| 3 | Masaüstü cam widget'ları (CPU/GPU/sıcaklık/RAM/ağ, takvim, hızlı başlatıcı) | ⏳ |
| 4 | Çoklu monitör profilleri, CPU/RAM optimizasyonu | ⏳ |

## Faz 1'de neler var?

**Dinamik Çentik** (ekranın üst ortası)
- Fareyle üzerine gelince (veya `Ctrl+Alt+N`) akıcı biçimde genişler, fare ayrılınca küçülür.
- **Müzik:** Spotify, YouTube (tarayıcı), Medya Oynatıcı vb. ile API anahtarı olmadan otomatik senkron (Windows SMTC).
  Albüm kapağı, şarkı/sanatçı, önceki / oynat-duraklat / sonraki, tıklanıp sürüklenebilen ilerleme çubuğu, ses düzeyi.
- **Araçlar ve Pano:** ekran alıntısı, hesap makinesi, dosyalar, görev yöneticisi + son kopyalanan 12 metin (yalnızca bellekte tutulur).
- **Ses çıkışı:** hoparlör / kulaklık arasında tek tıkla geçiş, ana ses düzeyi, sessize alma.
- Yeni şarkı başlayınca çentik birkaç saniyeliğine genişleyip şarkı adını gösterir (kapatılabilir).

## Faz 2'de neler var?

**Yüzen Dock** (ekranın alt ortası, hap şeklinde cam)
- Başlat (Windows menüsü), Dosya Gezgini, Windows görev çubuğundan otomatik içe aktarılan sabitlenmiş uygulamalar ve açık uygulamalar.
- Üzerine gelince hafif büyüme, altta açık uygulama çizgisi (öndeki uygulama vurgu renginde, dikkat isteyen turuncu).
- Tıklama: aç / öne getir / küçült; birden fazla pencere varsa sırayla geçer. Orta tık: yeni pencere. Sağ tık: sabitle, kaldır, kapat.
- Mini medya: kapak + oynat/duraklat + sonraki (kapağa tıklamak çentiği açar).
- **Kendi sistem tepsimiz:** ˄ okuna basınca uygulamaların tepsi simgeleri (Discord, Steam, NVIDIA...) Dock'un cam panelinde açılır;
  sol/sağ tık uygulamaya iletilir. Windows görev çubuğu hiç gösterilmez. (Tepsi barındırma: [ManagedShell](https://github.com/cairoshell/ManagedShell), Apache-2.0 — RetroBar'ın kullandığı kütüphane.)
- Ağ, ses (fare tekerleğiyle ayarlanır), pil; saat/tarih (tıklayınca bildirim merkezi).
- Başlat, Ara (Win+S), Görev görünümü (Win+Tab), Masaüstünü göster (sağ uç), boş alana sağ tık menüsü.
- **Windows görev çubuğunun yerini alır:** görev çubuğu penceresi gizlenir, Dock onun şeridine oturur.
  "Otomatik gizle" kullanılmaz ve ekranda yeni yer ayrılmaz; Windows'un çalışma alanı hiç değişmez —
  masaüstü simgeleri kıpırdamaz, pencereler aynı yerde biter, fare aşağı inince eski çubuk açılmaz.
- Windows ile açılışta masaüstü tamamen yüklenene kadar hiçbir şeye dokunulmaz. explorer.exe'ye dokunulmaz; orijinal durum diske kaydedilir ve
  çıkışta, Acil Çıkış'ta, çökme sonrası ilk açılışta veya `GlassShell.exe --restore-taskbar` ile geri gelir.

**Kontrol Merkezi (Ayarlar)** — tepsi simgesine tıklayın veya exe'yi/masaüstü kısayolunu tekrar açın
- Modülleri aç/kapat, Windows ile başlat, oyun modu.
- **Temalar:** Gece, Grafit, Okyanus, Gün Batımı, Orman, Lavanta, Buz + vurgu rengi seçimi.
- **Cam efekti:** Acrylic / Bulanık / **Ultra Performans** (bulanıklık kapalı), cam yoğunluğu.
- Çentik boyutları, gecikmeleri ve hangi monitörde görüneceği.
- Canlı CPU/RAM ölçümü (Performans sayfası), masaüstüne kısayol oluşturma.
- **Acil Çıkış** (`Ctrl+Alt+Shift+End`): her şeyi kapatır, Windows'u orijinal hâline döndürür.

## İndirme / Çalıştırma

### Güncelleme
Yeni sürümün exe'sini açmanız yeterli: çalışan eski kopya otomatik kapanır ve yenisi devralır
(tepsi simgesinin üzerine gelince sürüm numarası görünür). "Windows ile başlat" kaydı da yeni exe'ye güncellenir.

### Hazır exe (önerilen)
Her push'ta GitHub Actions Windows üzerinde derler:
**Actions → "Derle (Windows)" → son çalıştırma → Artifacts**
- `GlassShell-win-x64` — küçük exe, [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) gerekir.
- `GlassShell-win-x64-portable` — kurulum gerektirmez (.NET içinde). Bir klasördür; tüm dosyaları birlikte tutun ve `GlassShell.exe`'yi açın.

`v0.1.0` gibi bir etiket (tag) push'larsanız bu dosyalar otomatik olarak bir GitHub Release'e de eklenir.

### Kaynaktan
```powershell
# .NET 8 SDK gerekir
dotnet run --project src/GlassShell -c Release
# veya tek exe:
dotnet publish src/GlassShell -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o out
```

## Otomatik Windows testi
Her push'ta `.github/workflows/smoke.yml`, GitHub'ın Windows sunucusunda uygulamayı gerçekten çalıştırır
(`tools/smoke-test.ps1`): gerçek fare tıklamalarıyla çentik, Dock, tepsi paneli ve sağ tık menüsü, tam ekran
oyun modu, boşta CPU/RAM ve kapanışta görev çubuğunun geri gelmesi denetlenir. Ekran görüntüleri, rapor ve log
dal olmayan `refs/ci-results/smoke` referansına yazılır:
```bash
git fetch origin +refs/ci-results/smoke:refs/remotes/ci/smoke && git archive refs/remotes/ci/smoke | tar -x -C sonuçlar/
```

## Proje yapısı

```
src/GlassShell/
  Program.cs              Tek kopya kontrolü (ikinci açılış -> ayarları gösterir)
  App.cs                  Servisler + modül yöneticisi (aç/kapat, uyku/uyanma), tepsi menüsü, kısayollar
  Core/
    AppSettings.cs        Tüm ayarlar (%AppData%\GlassShell\settings.json)
    SettingsService.cs    Yükle / kaydet / değişiklik olayı
    ThemeManager.cs       Tema ön ayarları + DynamicResource fırçaları   <- yeni tema buraya
    PerformanceGuard.cs   Tam ekran algılayıcı (olay tabanlı + seyrek kontrol)
    IModule.cs            Modül sözleşmesi: Start/Stop/Suspend/Resume
    Monitors.cs, Autostart.cs, MemoryTrimmer.cs, Log.cs
  Interop/                Win32, DWM (Acrylic), Core Audio COM tanımları
  Services/               MediaService (SMTC), AudioService, ClipboardHistory
  UI/
    Controls.xaml         Tüm kontrol stilleri (çalışma anında yüklenir)   <- görünümü buradan değiştirin
    GlassWindow.cs        Yüzen cam pencerelerin temel sınıfı
    TrayHost.cs           Tepsi simgesi, global kısayollar, pano dinleyici
    SettingsWindow.cs     Kontrol Merkezi
  Modules/Notch/          Dinamik Çentik (pencere + Müzik/Araçlar/Ses panelleri)
  Modules/Dock/           Yüzen Dock (pencere, uygulama simgeleri, AppBar)
  Services/WindowTracker  Açık pencereleri izler (shell hook, yoklama yok)
  Core/TaskbarController  Windows görev çubuğu modları + güvenli geri alma
```

### Yeni bir tema eklemek
`Core/ThemeManager.cs` içindeki `Presets` listesine bir satır ekleyin:
```csharp
new ThemePreset("Kiraz", Tint: "#2A0F18", Accent: "#FF5C8A", Foreground: "#FFF0F4", TintOpacity: 0.55),
```
Ayarlar → Görünüm sayfasında otomatik olarak görünür.

### Yeni bir modül eklemek
`IModule`'u uygulayan bir sınıf yazıp `App.OnStartup` içinde `_modules` listesine ekleyin.
Oyun modu, ayar değişiklikleri ve kapatma otomatik olarak yönetilir.

## Performans tasarımı
- Her şey **olay tabanlı**: müzik değişimi (SMTC olayları), pano (WM_CLIPBOARDUPDATE), ön plan penceresi (WinEventHook).
- Animasyonlar yalnızca oynarken kare çizer (~230 ms), sonra render döngüsü tamamen durur.
- Saat saniyede bir değil, **dakika başında** güncellenir; şarkı ilerleme çubuğu yalnızca çentik açık ve müzik çalarken saniyede bir.
- Tepsi simgesi WinForms yüklemeden doğrudan `Shell_NotifyIcon` ile (birkaç MB tasarruf).
- Workstation GC, eşzamanlı (arka plan) GC kapalı; açılıştan sonra, oyun modunda ve Ayarlar kapanınca bellek iade edilir.
- Albüm kapakları küçültülerek çözülür (192 px).

## Sorun giderme
- **Windows görev çubuğu geri gelmediyse:** `Ctrl+Alt+Shift+End` (Acil Çıkış) veya Çalıştır'a (`Win+R`) `"<exe yolu>" --restore-taskbar` yazın.
  Son çare: Windows Ayarlar → Kişiselleştirme → Görev çubuğu → "Görev çubuğunu otomatik olarak gizle" kapatın.
- Log dosyası: `%AppData%\GlassShell\log.txt` (Ayarlar → Hakkında → Log dosyasını aç).
- Cam efekti: Acrylic/Bulanık modlarda köşeleri Windows 11 yuvarlatır (8 px). Tam hap şekli için Ultra Performans modu
  (Windows 11 bulanıklığı özel şekillere göre kesmiyor; bu yüzden bulanık modda pencere her an tam görünen boyutta tutulur).
- Bulanıklık görünmüyorsa: Windows Ayarlar → Kişiselleştirme → Renkler → **Saydamlık efektleri** açık olmalı.
  Ya da Ayarlar → Görünüm → **Ultra Performans** modunu seçin.
- Her şeyi sıfırlamak için `%AppData%\GlassShell\settings.json` dosyasını silin.

## Lisans
Henüz seçilmedi (açık kaynak için öneri: MIT). Bir `LICENSE` dosyası eklendiğinde burası güncellenecek.
