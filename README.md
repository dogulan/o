# Mac Mode

Windows 11'i tek tıkla macOS görünümüne geçiren, tek tıkla eski hâline döndüren yerel (native) uygulama.

C# / .NET 8 / WPF ve belgelenmiş Win32 çağrılarıyla yazıldı. Electron, tarayıcı motoru, DLL enjeksiyonu, sistem dosyası yaması ya da yönetici hakkı yoktur.

## Kurulum

1. [Actions](../../actions/workflows/windows.yml) sayfasında en son başarılı çalışmayı açın ve **MacMode-win-x64** dosyasını indirin (GitHub'da oturum açmış olmanız gerekir).
2. Zip'ten çıkan `MacMode.exe` dosyasını çalıştırın. .NET kurmanız gerekmez.
3. İlk çalıştırmada masaüstüne ve Başlat menüsüne **Mac Mode** kısayolu eklenir. Sonraki açılışlarda bu simgeye çift tıklayın.

Dosya dijital olarak imzalı değildir. Windows SmartScreen uyarırsa **Ek bilgi → Yine de çalıştır** deyin.

Kendiniz derlemek için (.NET 8 SDK gerekir):

```powershell
dotnet publish src/MacMode -c Release -r win-x64 -o publish
.\publish\MacMode.exe
```

## Windows'a dönmek

Aşağıdakilerin hepsi aynı işi yapar:

- **Ctrl+Shift+Alt+W** (arayüz donsa bile çalışır)
- Apple menüsü → **Windows Moduna Dön**
- Masaüstündeki **Mac Mode** simgesine yeniden çift tıklamak
- Kontrol Merkezi → **Windows Moduna Dön**

## Neler var

| Bölüm | İçerik |
| --- | --- |
| Açılış | Siyaha geçiş, Apple logosu, ilerleme çubuğu, isteğe bağlı açılış sesi |
| Menü çubuğu | Apple menüsü, etkin uygulamanın adı ve menüleri, Wi-Fi, Bluetooth, ses, pil, saat |
| Kontrol Merkezi | Wi-Fi ve Bluetooth anahtarı, parlaklık ve ses sürgüsü, medya denetimi, koyu görünüm |
| Dock | Büyüyen ikonlar, açılırken zıplama, çalışan uygulama noktası, dolu/boş çöp sepeti, sürükleyerek sıralama |
| Launchpad | Tüm uygulamalar, sayfalar, yazarak arama |
| Spotlight | **Alt+Space**: uygulama, dosya, ayar, hesap (`12,5*4+3`), web araması |
| Pencereler | Etkin pencere için kırmızı-sarı-yeşil düğmeler |
| Görünüm | macOS tarzı imleç seti, üç duvar kağıdı, sistem sesleri |
| Oyun kipi | Tam ekran oyun ya da video açılınca Dock ve menü çubuğu gizlenir |
| Ekranlar | Tüm ekranlar ya da yalnızca ana ekran |

Tercihler: Apple menüsü → **Mac Mode Ayarları…**

### Dock'u düzenlemek

- Eklemek için `.exe` ya da kısayolu Dock'a sürükleyin veya çalışan uygulamaya sağ tıklayıp **Dock'ta Tut** deyin.
- Çıkarmak için ikonu yukarı sürükleyip bırakın.
- Çöp sepetinin üzerine bırakılan dosyalar Geri Dönüşüm Kutusu'na taşınır.

### Kendi ikonlarınız ve sesleriniz

`%LOCALAPPDATA%\MacMode` klasörüne koyun:

- `Icons\uygulama-adı.png`: örneğin `spotify.png`, `finder.png`, `visual-studio-code.png`
- `Sounds\`: `chime.wav`, `pop.wav`, `trash.wav`, `notification.wav`, `alert.wav`

Çizim şablonları için `MacMode.exe --export-icons C:\ikonlar` tüm ikonları PNG olarak yazar.

## Nasıl iz bırakmıyor

1. Bir şey değiştirilmeden **önce** özgün durum `%LOCALAPPDATA%\MacMode\session.json` dosyasına yazılır: görev çubuğu, duvar kağıdı, ses şeması, çalışma alanı ve pencere konumları.
2. İmleçler yalnızca oturum için değişir. Kayıt defterindeki imleç şemasına hiç dokunulmaz.
3. Küçük bir bekçi süreç ana uygulamayı izler. Uygulama çökerse ya da Görev Yöneticisi'nden kapatılırsa Windows'u o geri getirir.
4. Elektrik kesilirse sonraki oturum açılışında tek seferlik (`RunOnce`) geri yükleme çalışır.

`explorer.exe` ve `System32` değiştirilmez. Görev çubuğu yalnızca gizlenir.

## Bilinen sınırlar

- **Çizimler ve sesler özgündür.** Apple'ın ikon, ses, duvar kağıdı ve yazı tipi dosyaları lisansları gereği dağıtılamaz. Benzerleri sıfırdan çizildi; yazı tipi olarak açık lisanslı Inter kullanılır.
- **Trafik ışıkları pencerenin içine gömülmez**, üst kenarına oturan bir kapsüldür. Üstte yer yoksa ve başlık çubuğu doluysa (büyütülmüş tarayıcı gibi) gizlenir. Uygulamanın kendi düğmeleri sağda kalır.
- **Cam efekti anlık görüntüdür.** Boşta GPU harcamamak için sürekli yeniden hesaplanmaz.
- **Dosya/Düzenle/Görünüm menüleri** uygulamanın kendi menüsünü okumaz. Ctrl+C, Ctrl+S gibi yaygın kısayolları gönderir.
- **Sistem tepsisi simgeleri** Mac Mode açıkken görünmez.
- **Windows Spotlight ve slayt gösterisi** duvar kağıtları geri yüklenir, ama o an gösterilen resim farklı olabilir.
- **Yönetici olarak çalışan pencereler** Mac Mode tarafından kapatılamaz ya da küçültülemez (Windows güvenlik kuralı).
- Alt+Space başka bir uygulamadaysa (ör. PowerToys Run) Spotlight **Ctrl+Alt+Space** ile açılır.
- .NET 8'in Microsoft desteği Kasım 2026'da bitti. Yeni sürüme geçiş, `MacMode.csproj` içindeki `TargetFramework` satırını değiştirmektir.

## Kaldırmak

Mac Mode Ayarları → Mac Mode → **Kaldır…** ya da Windows Ayarları → Uygulamalar → **Mac Mode**. Önce Windows eski hâline getirilir, sonra program ve veri klasörleri silinir.

## Geliştirme

```
src/MacMode/Core      Saf mantık (test edilir)
src/MacMode/Interop   Win32 ve COM tanımları
src/MacMode/System    Görev çubuğu, duvar kağıdı, ses, imleç, geri yükleme
src/MacMode/UI        Pencereler ve çizimler
tests/                Birim testleri: dotnet test tests/MacMode.Tests
tools/verify.ps1      Gerçek Windows masaüstünde uçtan uca doğrulama
```

Her gönderimde GitHub Actions uygulamayı derler, gerçek bir Windows masaüstünde açar, kapatır, zorla sonlandırır ve özgün durumun geri geldiğini karşılaştırır.

Lisanslar: Inter (SIL OFL 1.1, `src/MacMode/Assets/Fonts/OFL.txt`), Apple logosu yolu Simple Icons (CC0). Apple, macOS ve Finder, Apple Inc. ticari markalarıdır; bu proje Apple ile bağlantılı değildir.
