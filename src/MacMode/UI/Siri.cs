using System.Diagnostics;
using System.Globalization;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>Yanıt ve altındaki düğmeler.</summary>
internal sealed record SiriReply(string Text, params (string Label, Action Run)[] Actions);

/// <summary>
/// Siri'nin Mac Mode'daki karşılığı. Apple'ın yapay zekâsı Windows'ta çalışmaz; burada komutları bilgisayarın kendisi
/// anlar ve yapar. Genel sorular internete kendiliğinden gönderilmez: kullanıcı "Copilot'a Sor" ya da "Web'de Ara"yı seçer.
/// </summary>
internal sealed class Siri(Engine engine) : IDisposable
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private readonly List<System.Windows.Threading.DispatcherTimer> _timers = [];
    private static string File => Path.Combine(AppPaths.Data, "siri.json");

    public SiriHistory History { get; } = SiriHistory.Load(File);
    public SiriChat Current { get; private set; } = new();
    /// <summary>Son yanıtın düğmeleri (kaydedilmez).</summary>
    public SiriReply? Last { get; private set; }
    public bool Busy { get; private set; }
    /// <summary>Sohbet ya da liste değişti.</summary>
    public event Action? Changed;

    public void Select(SiriChat chat) { (Current, Last) = (chat, null); Changed?.Invoke(); }
    public void New() => Select(new SiriChat());

    public void Delete(SiriChat chat)
    {
        History.Chats.Remove(chat);
        Save();
        if (chat == Current) New(); else Changed?.Invoke();
    }

    public void DeleteAll() { History.Chats.Clear(); Save(); New(); }

    public void Pin(SiriChat chat) { chat.Pinned = !chat.Pinned; Save(); Changed?.Invoke(); }

    private void Save() => Log.Try("Siri geçmişi", () => History.Save(File));

    public async Task Ask(string text, MonitorInfo m)
    {
        text = text.Trim();
        if (text.Length == 0 || Busy) return;
        if (text.Length > 4000) text = text[..4000];
        var chat = Current;
        History.Add(chat, true, text, DateTime.Now);
        (Busy, Last) = (true, null);
        Changed?.Invoke();
        SiriReply reply;
        try
        {
            var wait = Task.Delay(280); // yanıt, soru balonu yerine oturduktan sonra gelsin
            reply = await Answer(text, m);
            await wait;
        }
        catch (Exception e) { Log.Error("Siri", e); reply = new("Bunu yaparken bir sorun çıktı. Yeniden dener misiniz?"); }
        Busy = false;
        if (!History.Chats.Contains(chat)) { Changed?.Invoke(); return; } // yanıt beklerken silindi
        History.Add(chat, false, reply.Text, DateTime.Now);
        if (chat == Current) Last = reply;
        Save();
        Changed?.Invoke();
    }

    private static SiriReply Say(string s) => new(s);

    private async Task<SiriReply> Answer(string text, MonitorInfo m)
    {
        var now = DateTime.Now;
        var i = SiriCommands.Parse(text, now);
        var s = engine.Status;
        switch (i.Action)
        {
            case SiriAction.Hello: return Say(now.Hour < 5 ? "Merhaba. Geç saatte buradasınız, nasıl yardımcı olabilirim?" : now.Hour < 12 ? "Günaydın! Size nasıl yardımcı olabilirim?" : now.Hour < 18 ? "Merhaba! Size nasıl yardımcı olabilirim?" : "İyi akşamlar! Size nasıl yardımcı olabilirim?");
            case SiriAction.Thanks: return Say("Rica ederim!");
            case SiriAction.WhoAreYou: return Say("Mac Mode'un Siri'siyim. Apple'ın yapay zekâsı yalnızca Apple aygıtlarında çalıştığı için ben onun yerine bu bilgisayardaki işleri yaparım: uygulama açarım, sesi ayarlarım, zamanlayıcı kurarım, takvime etkinlik eklerim. Siz web'de aratmadıkça ya da Copilot'a sormadıkça yazdıklarınız bu bilgisayardan çıkmaz.");
            case SiriAction.Help: return Say("Şunları deneyebilirsiniz:\n\n•  Spotify'ı aç\n•  Sesi %40 yap\n•  10 dakikalık zamanlayıcı kur\n•  20 dakika sonra fırını hatırlat\n•  Yarın 15:30'da toplantı ekle\n•  250'nin yüzde 18'i kaç\n•  Koyu moda geç\n•  Sonraki şarkı\n•  Ekrandaki metni kopyala\n•  Günaydın İngilizceye çevir\n•  Hava nasıl");

            case SiriAction.OpenApp: return OpenApp(i.Text);
            case SiriAction.CloseApp: return CloseApp(i.Text);

            case SiriAction.Volume or SiriAction.VolumeUp or SiriAction.VolumeDown or SiriAction.Mute or SiriAction.Unmute:
                if (!s.Audio.Available) return Say("Bu bilgisayarda bir ses çıkışı bulamadım.");
                if (i.Action == SiriAction.Mute) { if (!s.Audio.Muted) s.Audio.ToggleMute(); return Say("Ses kapalı."); }
                if (s.Audio.Muted) s.Audio.ToggleMute();
                var level = i.Action switch { SiriAction.Volume => i.Number / 100, SiriAction.VolumeUp => s.Audio.Level + .15, SiriAction.VolumeDown => s.Audio.Level - .15, _ => Math.Max(s.Audio.Level, .1) };
                level = Math.Clamp(level, 0, 1);
                s.Audio.Set(level);
                if (engine.Settings.VolumePop) SoundController.Play("pop");
                return Say($"Ses %{level * 100:0}.");
            case SiriAction.Brightness or SiriAction.BrightnessUp or SiriAction.BrightnessDown:
                if (await s.Brightness.ReadAsync() is not { } b) return Say("Bu ekranın parlaklığı yazılımla ayarlanamıyor.");
                b = Math.Clamp(i.Action == SiriAction.Brightness ? i.Number / 100 : b + (i.Action == SiriAction.BrightnessUp ? .2 : -.2), .05, 1);
                s.Brightness.Set(b);
                return Say($"Parlaklık %{b * 100:0}.");
            case SiriAction.Dark:
                if (Theme.Dark == i.On) return Say(i.On ? "Koyu görünüm zaten açık." : "Açık görünüm zaten etkin.");
                engine.Settings.Appearance = i.On ? Appearance.Dark : Appearance.Light;
                engine.ApplySettings(shell: true);
                return Say(i.On ? "Koyu görünüme geçtim." : "Açık görünüme geçtim.");
            case SiriAction.Wifi:
                if (!s.HasWifi) return new("Bu bilgisayarda Wi-Fi bulamadım.", ("Ağ Ayarları", () => Power.Open("ms-settings:network-status")));
                if (s.WifiOn == i.On) return Say(i.On ? "Wi-Fi zaten açık." : "Wi-Fi zaten kapalı.");
                await s.ToggleWifi();
                return Say(i.On ? "Wi-Fi'yi açtım." : "Wi-Fi'yi kapattım.");
            case SiriAction.Bluetooth:
                if (!s.HasBluetooth) return Say("Bu bilgisayarda Bluetooth bulamadım.");
                if (s.BluetoothOn == i.On) return Say(i.On ? "Bluetooth zaten açık." : "Bluetooth zaten kapalı.");
                await s.ToggleBluetooth();
                return Say(i.On ? "Bluetooth'u açtım." : "Bluetooth'u kapattım.");

            case SiriAction.Time: return Say($"Saat {now:HH:mm}.");
            case SiriAction.Date: return Say($"Bugün {now.ToString("d MMMM yyyy dddd", Tr)}.");
            case SiriAction.Battery: return Say(s.Battery is { } pct ? $"Pil %{pct}" + (s.Charging ? " ve şarj oluyor." : ".") : "Bu bilgisayarda pil yok; güç adaptöründen çalışıyor.");
            case SiriAction.Computer:
                var info = await Task.Run(SystemInfo.Read);
                return new($"{info.Model}\n\nÇip: {info.Cpu}\nGrafik: {info.Gpu}\nBellek: {info.Memory}\nSistem: {info.Windows}", ("Bu Mac Hakkında", () => AboutWindow.Open(m, engine)));
            case SiriAction.Calculate:
                var value = Calculator.Format(i.Number, Tr);
                return new(value, ("Kopyala", () => Log.Try("Pano", () => System.Windows.Clipboard.SetText(value))));

            case SiriAction.Timer or SiriAction.Reminder: return Remind(i, m, now);
            case SiriAction.Event: return AddEvent(i, now);

            case SiriAction.Lock: Later(Power.Lock); return Say("Ekranı kilitliyorum.");
            case SiriAction.Sleep: Later(Power.Sleep); return Say("Bilgisayarı uyutuyorum.");
            case SiriAction.Restart: return new("Bilgisayarı yeniden başlatmamı ister misiniz? Önce çalışmalarınızı kaydedin.", ("Yeniden Başlat", Power.Restart));
            case SiriAction.ShutDown: return new("Bilgisayarı kapatmamı ister misiniz? Önce çalışmalarınızı kaydedin.", ("Kapat", Power.ShutDown));
            case SiriAction.EmptyTrash: engine.ConfirmEmptyTrash(m); return Say("Onaylarsanız Çöp Sepeti'ni boşaltacağım.");
            case SiriAction.Screenshot: Later(() => Power.Open("ms-screenclip:")); return Say("Alanı seçin.");
            case SiriAction.Vision: Later(() => engine.OpenVision(m)); return Say("Ekranda bir alan seçin.");

            case SiriAction.Play or SiriAction.Pause or SiriAction.Next or SiriAction.Previous or SiriAction.NowPlaying: return await Media(i.Action);
            case SiriAction.MissionControl: Later(() => engine.OpenMissionControl(m)); return Say("Tüm pencereleriniz burada.");
            case SiriAction.Launchpad: Later(() => engine.ToggleLaunchpad(m)); return Say("Uygulamalarınız burada.");
            case SiriAction.Settings: engine.OpenSettings(); return Say("Mac Mode Ayarları'nı açtım.");
            case SiriAction.ExitMacMode: return new("Windows'a dönmemi ister misiniz? Görev çubuğu, duvar kağıdı ve sesler eski hâline gelir.", ("Windows Moduna Dön", () => engine.RequestExit("Siri")));

            case SiriAction.Weather: Web(i.Text); return Say("Hava durumunu tarayıcınızda açtım.");
            case SiriAction.Translate: Power.Open($"https://translate.google.com/?sl=auto&tl={i.Language}&text={Uri.EscapeDataString(i.Text)}&op=translate"); return Say($"“{i.Text}” çevirisini tarayıcınızda açtım.");
            case SiriAction.WebSearch: Web(i.Text.Length > 0 ? i.Text : text); return Say($"“{(i.Text.Length > 0 ? i.Text : text)}” için web sonuçlarını açtım.");
            default:
                return new("Bunu bu bilgisayarda yanıtlayamıyorum. İsterseniz sorunuzu Copilot'a iletebilir ya da web'de arayabilirim.", ("Copilot'a Sor", () => Copilot(text)), ("Web'de Ara", () => Web(text)));
        }
    }

    public static void Web(string text) => Power.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(text));

    public static void Copilot(string text) => Power.Open("https://copilot.microsoft.com/?q=" + Uri.EscapeDataString(text));

    /// <summary>Yanıt okunabilsin diye ekranı kaplayan işler biraz bekler.</summary>
    private static async void Later(Action a) { await Task.Delay(750); Log.Try("Siri işi", a); }

    private SiriReply OpenApp(string spoken)
    {
        if (FindApp(spoken) is { } hit) { hit.Open(); return Say($"{hit.Name} açılıyor."); }
        return new($"“{spoken}” adında bir uygulama bulamadım.", ("Web'de Ara", () => Web(spoken)), ("App Store'da Ara", () => Power.Open("ms-windows-store://search/?query=" + Uri.EscapeDataString(spoken))));
    }

    private (string Name, Action Open)? FindApp(string spoken)
    {
        // Mac adları: Windows'taki karşılıkları açılır
        // Türkçe söylenen Windows uygulamaları: Windows başka dildeyse dizinde o dildeki adıyla durur
        static (string, Action)? Known(string n) => n switch
        {
            "komut istemi" => ("Komut İstemi", () => Power.Open("cmd.exe")),
            "denetim masasi" => ("Denetim Masası", () => Power.Open("control.exe")),
            "kamera" => ("Kamera", () => Power.Open("microsoft.windows.camera:")),
            "fotograflar" => ("Fotoğraflar", () => Power.Open("ms-photos:")),
            "saat" => ("Saat", () => Power.Open("ms-clock:")),
            "ekran alintisi araci" => ("Ekran Alıntısı Aracı", () => Power.Open("ms-screenclip:")),
            _ => null,
        };
        foreach (var n in SiriCommands.AppNames(spoken))
        {
            (string, Action)? mac = n switch
            {
                "finder" or "dosya gezgini" or "dosyalar" => ("Finder", () => Power.Open("explorer.exe")),
                "safari" or "tarayici" or "internet" => ("Tarayıcı", () => Power.Open("https://www.google.com")),
                "ayarlar" or "sistem ayarlari" => ("Sistem Ayarları", () => Power.Open("ms-settings:")),
                "app store" or "magaza" => ("App Store", () => Power.Open("ms-windows-store:")),
                "notlar" or "not defteri" or "notepad" => ("Notlar", () => Power.Open("notepad.exe")),
                "etkinlik monitoru" or "gorev yoneticisi" => ("Etkinlik Monitörü", () => Power.Open("taskmgr.exe")),
                "terminal" => ("Terminal", () => { if (!Power.Open("wt.exe")) Power.Open("cmd.exe"); }),
                "hesap makinesi" => ("Hesap Makinesi", () => Power.Open("calc.exe")),
                "takvim" => ("Takvim", () => Power.Open("outlookcal:")),
                "cop" or "cop sepeti" => ("Çöp Sepeti", RecycleBin.Open),
                "indirilenler" => ("İndirilenler", () => Power.Open(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"))),
                _ => null,
            };
            if (mac != null) return mac;
            var best = engine.Apps.All.Select(a => (S: SearchRanker.Score(n, a.Folded), App: a)).Where(x => x.S >= 600).OrderByDescending(x => x.S).FirstOrDefault();
            if (best.App is { } app) return (app.Name, () => AppIndex.Launch(app));
            if (Known(n) is { } known) return known;
        }
        return null;
    }

    private SiriReply CloseApp(string spoken)
    {
        foreach (var n in SiriCommands.AppNames(spoken))
        {
            var hits = engine.Tracker.Windows.Where(w => SearchRanker.Score(n, SearchRanker.Fold(engine.AppName(w))) >= 600).ToList();
            if (hits.Count == 0) continue;
            var name = engine.AppName(hits[0]);
            hits.ForEach(w => WindowTracker.CloseWindow(w.Hwnd));
            return Say($"{name} kapatılıyor.");
        }
        return Say($"“{spoken}” şu anda açık değil.");
    }

    private SiriReply Remind(SiriIntent i, MonitorInfo m, DateTime now)
    {
        var due = i.When!.Value;
        var title = i.Action == SiriAction.Timer ? "Zamanlayıcı" : i.Text.Length > 0 ? i.Text : "Hatırlatma";
        var t = new System.Windows.Threading.DispatcherTimer { Interval = due - now };
        t.Tick += (_, _) =>
        {
            t.Stop();
            _timers.Remove(t);
            SoundController.Play("notification");
            BannerWindow.Show(m, title, i.Action == SiriAction.Timer ? "Süre doldu." : $"Saat {DateTime.Now:HH:mm}");
        };
        t.Start();
        _timers.Add(t);
        var span = due - now;
        var length = span.TotalSeconds < 60 ? $"{span.TotalSeconds:0} saniye" : span.TotalMinutes < 60 || span.TotalMinutes % 60 != 0 && span.TotalHours < 2 ? $"{Math.Round(span.TotalMinutes, 1).ToString("0.#", Tr)} dakika" : $"{Math.Round(span.TotalHours, 1).ToString("0.#", Tr)} saat";
        return new((i.Action == SiriAction.Timer ? $"{length} için zamanlayıcı kurdum." : $"Tamam, saat {due:HH:mm} için hatırlatma kurdum.") + " Mac Mode açık kaldığı sürece çalışır.",
            ("İptal Et", () => { t.Stop(); _timers.Remove(t); BannerWindow.Show(m, title, "İptal edildi."); }));
    }

    private static SiriReply AddEvent(SiriIntent i, DateTime now)
    {
        var title = i.Text.Length > 0 ? i.Text : "Yeni etkinlik";
        var file = Path.Combine(AppPaths.Cache, "etkinlik.ics");
        if (!Log.Try("Takvim", () => AtomicFile.Write(file, CalendarFile.Make(title, i.When!.Value, !i.On, Guid.NewGuid() + "@macmode", DateTime.UtcNow)))) return Say("Etkinliği hazırlayamadım.");
        Power.Open(file);
        var when = i.When!.Value.ToString(i.On ? "d MMMM dddd HH:mm" : "d MMMM dddd", Tr);
        return new($"“{title}”, {when} için hazır. Açılan takvim uygulamasında kaydetmeyi onaylayın.", ("Yeniden Aç", () => Power.Open(file)));
    }

    private async Task<SiriReply> Media(SiriAction a)
    {
        if (await engine.Status.ReadMediaAsync() is not { } media) return Say("Şu anda çalan bir şey yok.");
        var what = media.Artist.Length > 0 ? $"{media.Artist} – {media.Title}" : media.Title;
        switch (a)
        {
            case SiriAction.Play: await media.Session.TryPlayAsync(); return Say($"Çalıyor: {what}");
            case SiriAction.Pause: await media.Session.TryPauseAsync(); return Say("Duraklattım.");
            case SiriAction.Next: await media.Session.TrySkipNextAsync(); return Say("Sonraki parçaya geçtim.");
            case SiriAction.Previous: await media.Session.TrySkipPreviousAsync(); return Say("Önceki parçaya döndüm.");
            default: return Say((media.Playing ? "Çalıyor: " : "Duraklatıldı: ") + what);
        }
    }

    public void Dispose() { _timers.ForEach(t => t.Stop()); _timers.Clear(); }
}
