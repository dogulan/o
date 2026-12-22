using MacMode.Core;
using Xunit;

public class SiriCommandTests
{
    // Salı
    private static readonly DateTime Now = new(2026, 12, 22, 14, 10, 0);
    private static SiriIntent P(string s) => SiriCommands.Parse(s, Now);

    [Theory]
    [InlineData("Merhaba", SiriAction.Hello)]
    [InlineData("Siri", SiriAction.Hello)]
    [InlineData("teşekkürler", SiriAction.Thanks)]
    [InlineData("Neler yapabilirsin?", SiriAction.Help)]
    [InlineData("Saat kaç?", SiriAction.Time)]
    [InlineData("bugün günlerden ne", SiriAction.Date)]
    [InlineData("Bugün ayın kaçı?", SiriAction.Date)]
    [InlineData("pilim yüzde kaç", SiriAction.Battery)]
    [InlineData("Sesi kapat", SiriAction.Mute)]
    [InlineData("sessize al", SiriAction.Mute)]
    [InlineData("sesi aç", SiriAction.Unmute)]
    [InlineData("sesi biraz kıs", SiriAction.VolumeDown)]
    [InlineData("sesi yükselt lütfen", SiriAction.VolumeUp)]
    [InlineData("parlaklığı azalt", SiriAction.BrightnessDown)]
    [InlineData("parlaklığı artır", SiriAction.BrightnessUp)]
    [InlineData("ekranı kilitle", SiriAction.Lock)]
    [InlineData("bilgisayarı uyut", SiriAction.Sleep)]
    [InlineData("bilgisayarı kapat", SiriAction.ShutDown)]
    [InlineData("bilgisayarı yeniden başlat", SiriAction.Restart)]
    [InlineData("çöp sepetini boşalt", SiriAction.EmptyTrash)]
    [InlineData("ekran görüntüsü al", SiriAction.Screenshot)]
    [InlineData("ekrandaki metni kopyala", SiriAction.Vision)]
    [InlineData("müziği durdur", SiriAction.Pause)]
    [InlineData("sonraki şarkı", SiriAction.Next)]
    [InlineData("şarkıyı geç", SiriAction.Next)]
    [InlineData("müzik çal", SiriAction.Play)]
    [InlineData("çalan şarkı ne", SiriAction.NowPlaying)]
    [InlineData("Windows moduna dön", SiriAction.ExitMacMode)]
    [InlineData("windows'a dön", SiriAction.ExitMacMode)]
    [InlineData("yarın hava nasıl", SiriAction.Weather)]
    [InlineData("İstanbul hava durumu", SiriAction.Weather)]
    [InlineData("Türkiye'nin başkenti neresi?", SiriAction.None)]
    [InlineData("bana bir şiir yaz", SiriAction.None)]
    [InlineData("", SiriAction.None)]
    [InlineData("???", SiriAction.None)]
    public void Understands(string text, SiriAction expected) => Assert.Equal(expected, P(text).Action);

    [Theory]
    [InlineData("sesi %40 yap", 40)]
    [InlineData("sesi yüzde 65'e getir", 65)]
    [InlineData("ses 20", 20)]
    [InlineData("sesi sonuna kadar aç", 100)]
    public void Volume(string text, double value) => Assert.Equal((SiriAction.Volume, value), (P(text).Action, P(text).Number));

    [Theory]
    [InlineData("koyu modu aç", true)]
    [InlineData("koyu moda geç", true)]
    [InlineData("koyu modu kapat", false)]
    [InlineData("açık temaya geç", false)]
    public void Dark(string text, bool on) => Assert.Equal((SiriAction.Dark, on), (P(text).Action, P(text).On));

    [Theory]
    [InlineData("bluetooth'u kapat", SiriAction.Bluetooth, false)]
    [InlineData("wifi'yi aç", SiriAction.Wifi, true)]
    [InlineData("Wi-Fi'yi kapat", SiriAction.Wifi, false)]
    public void Radios(string text, SiriAction action, bool on) => Assert.Equal((action, on), (P(text).Action, P(text).On));

    [Theory]
    [InlineData("Safari'yi aç", SiriAction.OpenApp, "Safari'yi")]
    [InlineData("hesap makinesini aç", SiriAction.OpenApp, "hesap makinesini")]
    [InlineData("aç Spotify", SiriAction.OpenApp, "Spotify")]
    [InlineData("Discord uygulamasını kapat", SiriAction.CloseApp, "Discord")]
    [InlineData("kedi videoları ara", SiriAction.WebSearch, "kedi videoları")]
    [InlineData("internette en yakın eczane bul ara", SiriAction.WebSearch, "en yakın eczane")]
    public void TextArguments(string text, SiriAction action, string arg) => Assert.Equal((action, arg), (P(text).Action, P(text).Text));

    [Theory]
    [InlineData("Spotify'ı", "spotify")]
    [InlineData("safariyi", "safari")]
    [InlineData("hesap makinesini", "hesap makinesi")]
    [InlineData("notları", "notlar")]
    [InlineData("chrome'u", "chrome")]
    public void AppNameSuffixes(string spoken, string name) => Assert.Contains(name, SiriCommands.AppNames(spoken));

    [Theory]
    [InlineData("12 çarpı 5 kaç eder", 60)]
    [InlineData("250'nin yüzde 18'i kaç", 45)]
    [InlineData("100 bölü 8", 12.5)]
    [InlineData("3,5*2", 7)]
    [InlineData("200+15% kaç", 230)]
    public void Calculates(string text, double v) => Assert.Equal((SiriAction.Calculate, v), (P(text).Action, P(text).Number));

    [Theory]
    [InlineData("10 dakikalık zamanlayıcı kur", 10)]
    [InlineData("yarım saat zamanlayıcı", 30)]
    [InlineData("1,5 saatlik zamanlayıcı kur", 90)]
    [InlineData("5 dakikaya alarm kur", 5)]
    public void Timers(string text, double minutes) => Assert.Equal((SiriAction.Timer, TimeSpan.FromMinutes(minutes)), (P(text).Action, P(text).After!.Value));

    [Fact]
    public void Reminders()
    {
        var r = P("20 dakika sonra fırını kapatmamı hatırlat");
        Assert.Equal((SiriAction.Reminder, "Fırını kapatmamı", Now.AddMinutes(20)), (r.Action, r.Text, r.When!.Value));
        r = P("bana saat 18:30'da ilacımı hatırlat");
        Assert.Equal((SiriAction.Reminder, "Ilacımı".Replace('I', 'İ'), new DateTime(2026, 12, 22, 18, 30, 0)), (r.Action, r.Text, r.When!.Value));
        // Yarınki hatırlatma bilgisayar kapansa da kalmalı: takvime yazılır
        Assert.Equal(SiriAction.Event, P("yarın 9'da çöpü çıkarmayı hatırlat").Action);
    }

    [Theory]
    [InlineData("yarın 15:30'da diş hekimi randevusu ekle", "2026-12-23 15:30", true)]
    [InlineData("cuma günü saat 20:00 toplantı ekle", "2026-12-25 20:00", true)]
    [InlineData("salı günü toplantı ekle", "2026-12-29 09:00", false)]
    [InlineData("15 ocak doğum günü takvime ekle", "2027-01-15 09:00", false)]
    [InlineData("akşam 8'de halı saha etkinliği oluştur", "2026-12-22 20:00", true)]
    [InlineData("öbür gün saat 3'te toplantı ekle", "2026-12-24 15:00", true)]
    [InlineData("31.12.2026 yılbaşı partisi takvime ekle", "2026-12-31 09:00", false)]
    public void Events(string text, string when, bool timed)
    {
        var e = P(text);
        Assert.Equal((SiriAction.Event, DateTime.Parse(when), timed), (e.Action, e.When!.Value, e.On));
    }

    [Fact]
    public void EventTitleKeepsOnlyTheSubject()
    {
        Assert.Equal("Diş hekimi randevusu", P("yarın 15:30'da diş hekimi randevusu ekle").Text);
        Assert.Equal("Yılbaşı partisi", P("31.12.2026 yılbaşı partisi takvime ekle").Text);
        Assert.Equal(SiriAction.None, P("32.13.2026").Action);
    }

    [Theory]
    [InlineData("günaydın dünya ingilizceye çevir", "günaydın dünya", "en")]
    [InlineData("nasılsın almanca nasıl denir", "nasılsın", "de")]
    public void Translates(string text, string rest, string lang) => Assert.Equal((SiriAction.Translate, rest, lang), (P(text).Action, P(text).Text, P(text).Language));

    [Theory]
    [InlineData("saat kaç", true)]
    [InlineData("dünyanın en yüksek dağı hangi", true)]
    [InlineData("bana bir mektup yaz", true)]
    [InlineData("chrome", false)]
    [InlineData("visual studio", false)]
    [InlineData("12*5", false)]
    [InlineData("bütçe 2027", false)]
    public void RequestDetection(string text, bool yes) => Assert.Equal(yes, SiriCommands.LooksLikeRequest(text, Now));

    [Fact]
    public void NeverThrows()
    {
        string[] parts = ["yarın", "99", "saat", "%", "'", "31", "şubat", "24:61", "yüzde", "aç", "kapat", "hatırlat", "dakika", "00000000000000000000", "ses", "çevir", "?", "ingilizce", "buçuk", "öbür", "akşam", "."];
        var r = new Random(4);
        for (var i = 0; i < 20000; i++)
        {
            var s = string.Join(' ', Enumerable.Range(0, r.Next(1, 7)).Select(_ => parts[r.Next(parts.Length)]));
            SiriCommands.Parse(s, Now);
            SiriCommands.LooksLikeRequest(s, Now);
        }
    }
}

public class SiriHistoryTests
{
    [Fact]
    public void RoundTripsAndOrdersPinnedFirst()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        var h = new SiriHistory();
        SiriChat a = new(), b = new();
        h.Add(a, true, "Saat kaç?", new(2026, 1, 1));
        h.Add(a, false, "Saat 10.00.", new(2026, 1, 1));
        h.Add(b, true, "Merhaba", new(2026, 1, 2));
        a.Pinned = true;
        try
        {
            h.Save(path);
            var r = SiriHistory.Load(path);
            Assert.Equal(["Saat kaç?", "Merhaba"], r.Ordered.Select(c => c.Title));
            Assert.Equal(2, r.Chats[0].Messages.Count);
            File.WriteAllText(path, "[null, {\"Messages\": null}, {\"Title\": null, \"Messages\": [{\"Text\": null}, {\"Text\": \"x\"}]}]");
            Assert.Single(SiriHistory.Load(path).Chats);
            File.WriteAllText(path, "{bozuk");
            Assert.Empty(SiriHistory.Load(path).Chats);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void KeepsAtMostSixtyChatsButNeverDropsPinned()
    {
        var h = new SiriHistory();
        var first = new SiriChat { Pinned = true };
        h.Add(first, true, "ilk", new(2020, 1, 1));
        for (var i = 0; i < 80; i++) h.Add(new SiriChat(), true, "s" + i, new DateTime(2026, 1, 1).AddMinutes(i));
        Assert.Equal(60, h.Chats.Count);
        Assert.Contains(first, h.Chats);
    }

    [Fact]
    public void CalendarFileEscapesText()
    {
        var s = CalendarFile.Make("Yemek, sonra; film\nEND:VEVENT", new(2026, 12, 23, 15, 30, 0), false, "u", new(2026, 12, 22, 11, 0, 0));
        Assert.Contains("DTSTART:20261223T153000\r\n", s);
        Assert.Contains(@"SUMMARY:Yemek\, sonra\; film\nEND:VEVENT", s);
        Assert.Contains("DTSTART;VALUE=DATE:20261223\r\nDTEND;VALUE=DATE:20261224", CalendarFile.Make("x", new(2026, 12, 23), true, "u", DateTime.UnixEpoch));
    }

    [Fact]
    public void OldDefaultWallpaperMovesToGoldenGate()
    {
        Assert.Equal("AltinKapi", Settings.FromJson("""{"Wallpaper": "Alacakaranlik"}""").Wallpaper);
        Assert.Equal("MaviDalga", Settings.FromJson("""{"Wallpaper": "MaviDalga"}""").Wallpaper);
        // 2.0'da bilerek seçilen eski resim korunur
        Assert.Equal("Alacakaranlik", Settings.FromJson(new Settings { Wallpaper = "Alacakaranlik" }.ToJson()).Wallpaper);
        Assert.Equal(1, Settings.FromJson("""{"GlassTint": 7}""").GlassTint);
    }
}
