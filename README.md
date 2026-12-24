# Mac Mode

Windows 11'i tek tıkla **macOS 27 "Golden Gate"** görünümüne geçiren, tek tıkla eski hâline döndüren yerel (native) uygulama.

C# / .NET 10 / WPF ve belgelenmiş Win32 çağrılarıyla yazıldı. Electron, tarayıcı motoru, DLL enjeksiyonu, sistem dosyası yaması ya da yönetici hakkı yoktur.

## Kurulum

1. [Actions](../../actions/workflows/windows.yml) sayfasında en son başarılı çalışmayı açın ve **MacMode-win-x64** dosyasını indirin (GitHub'da oturum açmış olmanız gerekir).
2. Zip'ten çıkan `MacMode.exe` dosyasını çalıştırın. .NET kurmanız gerekmez.
3. İlk çalıştırmada masaüstüne ve Başlat menüsüne **Mac Mode** kısayolu eklenir. Sonraki açılışlarda bu simgeye çift tıklayın.

Dosya dijital olarak imzalı değildir. Windows SmartScreen uyarırsa **Ek bilgi → Yine de çalıştır** deyin.

Kendiniz derlemek için (.NET 10 SDK gerekir):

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

## 2.0 ile gelenler: macOS 27

- **Liquid Glass**: yeni cam kenarları, daha okunaklı zemin ve camı ultra şeffaftan tamamen renkliye kadar ayarlayan sürgü (Ayarlar → Görünüm).
- **Saydam menü çubuğu**, dolu pil simgesi ve Siri düğmesi. Pil yüzdesi, ses, Bluetooth ve Spotlight simgeleri istenirse açılır (Ayarlar → Menü Çubuğu).
- **Siri**: menü çubuğundan koyu cam panel, ayrıca sohbet geçmişli Siri uygulaması. Türkçe komutları bilgisayarınızda anlar: "Spotify'ı aç", "sesi %40 yap", "10 dakikalık zamanlayıcı kur", "yarın 15:30'da toplantı ekle", "250'nin yüzde 18'i kaç", "koyu moda geç".
- **Spotlight "Ara ya da Sor"**: soru ya da komut yazınca ilk sonuç Siri'ye Sor olur.
- **Görsel Zeka**: ekranda bir alan seçin; metnini kopyalayın, Siri'ye taşıyın, çevirin ya da görselini arayın.
- Köşelere kadar uzanan kenar çubukları, tek tip pencere köşeleri, arkadaki pencerede içi boş düğmeler, yeni Kontrol Merkezi ve dört yeni duvar kağıdı.

## Neler var

| Bölüm | İçerik |
| --- | --- |
| Açılış | Siyaha geçiş, Apple logosu, ilerleme çubuğu, isteğe bağlı açılış sesi |
| Menü çubuğu | Apple menüsü, etkin uygulamanın adı ve menüleri, pil, Wi-Fi, Kontrol Merkezi, Siri, saat |
| Kontrol Merkezi | Wi-Fi ve Bluetooth anahtarı, parlaklık ve ses sürgüsü, medya denetimi, koyu görünüm, ekran görüntüsü, Görsel Zeka |
| Dock | Büyüyen ikonlar, açılırken zıplama, çalışan uygulama noktası, dolu/boş çöp sepeti, sürükleyerek sıralama |
| Launchpad | **Win** tuşu Başlat menüsü yerine Launchpad'i açar; tüm uygulamalar, sayfalar, yazarak arama |
| Spotlight | **Alt+Space**: uygulama, dosya, ayar, hesap (`12,5*4+3`), Siri, web araması |
| Pencereler | Windows'un küçült/büyüt/kapat düğmelerinin yerinde kırmızı-sarı-yeşil düğmeler. Yeşilin üzerinde bekleyince yerleştirme menüsü |
| Mission Control | **Win+Tab**: tüm pencereler canlı görüntüleriyle yan yana |
| Uygulama değiştirici | **Alt+Tab**: uygulamalar arasında geçiş. **Alt + Tab'ın üstündeki tuş**: aynı uygulamanın pencereleri |
| Bildirim Merkezi | Saate tıklayınca takvim, saat, pil ve çalan parça; Windows bildirimlerine düğme |
| Animasyonlar | Pencere Dock'a cin gibi süzülür ve geri açılır; Dock ikonları büyüyerek gelir, bildirimde zıplar; paneller yaylanarak açılır, solarak kapanır |
| Ses göstergesi | Ses tuşlarında ekranın altında 16 bölmeli Mac göstergesi |
| Görünüm | macOS tarzı imleç seti, yedi duvar kağıdı, sistem sesleri |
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

1. Bir şey değiştirilmeden **önce** özgün durum `%LOCALAPPDATA%\MacMode\session.json` dosyasına yazılır: görev çubuğu, duvar kağıdı, ses şeması ve pencere konumları.
2. İmleçler yalnızca oturum için değişir. Kayıt defterindeki imleç şemasına hiç dokunulmaz.
3. Küçük bir bekçi süreç ana uygulamayı izler. Uygulama çökerse ya da Görev Yöneticisi'nden kapatılırsa Windows'u o geri getirir.
4. Elektrik kesilirse sonraki oturum açılışında tek seferlik (`RunOnce`) geri yükleme çalışır. Mac Mode o sırada açıksa hiçbir şeye dokunmaz.

Win, Alt+Tab, Win+Tab ve ses tuşları bir klavye kancasıyla yakalanır. Kanca Mac Mode'un kendi sürecinde çalışır, basılan tuşları kaydetmez, süreç kapanınca kendiliğinden yok olur ve tam ekran oyunda kaldırılır. Ayarlar → Pencere ve Oyun bölümünden her biri kapatılabilir.

`explorer.exe` ve `System32` değiştirilmez. Görev çubuğu yalnızca gizlenir.

## Siri ve gizlilik

Apple'ın Siri AI modeli yalnızca Apple aygıtlarında çalışır; Windows'a getirilemez. Buradaki Siri, komutları bilgisayarınızda çözümleyen yerel bir yardımcıdır:

- Yazdıklarınız kendiliğinden hiçbir yere gönderilmez. Genel sorularda **Copilot'a Sor** ve **Web'de Ara** düğmeleri çıkar; metin ancak siz basınca tarayıcıda açılır. "Hava nasıl", "… çevir" ve "… ara" komutları da tarayıcıda Google sayfası açar.
- Sohbetler `%LOCALAPPDATA%\MacMode\siri.json` dosyasında durur; tek tek ya da topluca silinebilir.
- Görsel Zeka metni Windows'un yerleşik tanımasıyla, çevrimdışı okur. **Görsel Ara** resmi panoya kopyalar ve Google Lens sayfasını açar; yapıştırmak size kalır.
- Zamanlayıcı ve hatırlatmalar Mac Mode açık olduğu sürece çalışır. İleri tarihli hatırlatmalar takvim uygulamanıza etkinlik olarak açılır.
- Mikrofon düğmesi Windows'un sesle yazmasını (Win+H) başlatır.

## Bilinen sınırlar

- **Çizimler ve sesler özgündür.** Apple'ın ikon, ses, duvar kağıdı ve yazı tipi dosyaları lisansları gereği dağıtılamaz. Benzerleri sıfırdan çizildi; yazı tipi olarak açık lisanslı Inter kullanılır.
- **Mac pencere düğmeleri bir örtüdür.** Uygulamanın penceresi değiştirilmez; düğmelerin üstüne başlığın rengiyle boyanmış küçük bir katman konur. Sıradan başlık çubuğunda düğmeler solda, başlık ortadadır. Chrome, Gezgin, VS Code gibi solunda sekme ya da menü olan uygulamalarda düğmeler sağda, Windows düğmelerinin yerindedir.
- **Düğmelerini gizli çizen uygulamalar** (kendi düğmelerini Windows'a bildirmeyenler) kendi düğmeleriyle kalır.
- **Yönetici olarak çalışan pencereler** (Görev Yöneticisi gibi) kendi düğmelerini korur, öndeyken Win/Alt+Tab da Windows'unkini açar. Windows güvenlik kuralı sıradan uygulamaların bunlara komut göndermesini engeller.
- **Bir ekranda oyun açıkken** öteki ekrandaki pencerelerde geçici olarak Windows düğmeleri görünür. Oyun sırasında işlemci harcanmasın diye Mac düğmeleri kapatılır, oyun bitince geri gelir.
- **Pencere animasyonları**, Windows'ta "Animasyon efektleri" kapalıysa oynatılmaz.
- **Cam efekti anlık görüntüdür.** Boşta GPU harcamamak için sürekli yeniden hesaplanmaz.
- **Dosya/Düzenle/Görünüm menüleri** uygulamanın kendi menüsünü okumaz. Ctrl+C, Ctrl+S gibi yaygın kısayolları gönderir.
- **Sistem tepsisi simgeleri** Mac Mode açıkken görünmez.
- **Hareketli duvar kağıtları** (Wallpaper Engine, Lively gibi) Mac duvar kağıdı açıkken gizlenir, çıkışta geri gelir. Kendi hareketli duvar kağıdınızı tutmak için Ayarlar → Duvar Kağıdı → **Mac Mode duvar kağıdını kullan** seçeneğini kapatın.
- **Windows Spotlight ve slayt gösterisi** duvar kağıtları geri yüklenir, ama o an gösterilen resim farklı olabilir.
- Alt+Space başka bir uygulamadaysa (ör. PowerToys Run) Spotlight **Ctrl+Alt+Space** ile açılır.
- .NET 10 (LTS) kullanılır; Microsoft desteği Kasım 2028'e kadar sürer.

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

Her gönderimde GitHub Actions uygulamayı derler, gerçek Windows Server 2025 ve Windows 11 masaüstlerinde açar, kapatır, zorla sonlandırır ve özgün durumun geri geldiğini karşılaştırır. Ayrı bir iş (`.github/ekranlar`) sanal ikinci ekranla çift monitörü ve gerçek bir Direct3D tam ekran programıyla oyun kipini dener. Pil, Wi-Fi, Bluetooth ve ekran parlaklığı bu makinelerde olmadığından otomatik denenmez.

Lisanslar: Inter (SIL OFL 1.1, `src/MacMode/Assets/Fonts/OFL.txt`), Apple logosu yolu Simple Icons (CC0). Apple, macOS ve Finder, Apple Inc. ticari markalarıdır; bu proje Apple ile bağlantılı değildir.
