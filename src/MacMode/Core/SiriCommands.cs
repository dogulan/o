using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MacMode.Core;

public enum SiriAction
{
    None, Hello, Thanks, WhoAreYou, Help,
    OpenApp, CloseApp, Volume, VolumeUp, VolumeDown, Mute, Unmute, Brightness, BrightnessUp, BrightnessDown, Dark, Wifi, Bluetooth,
    Time, Date, Battery, Computer, Calculate, Timer, Reminder, Event,
    Lock, Sleep, Restart, ShutDown, EmptyTrash, Screenshot, Vision, Play, Pause, Next, Previous, NowPlaying,
    MissionControl, Launchpad, Settings, ExitMacMode, WebSearch, Weather, Translate,
}

/// <param name="Text">Uygulama adı, arama metni, etkinlik başlığı…</param>
/// <param name="Number">Yüzde (0-100) ya da hesabın sonucu</param>
public sealed record SiriIntent(SiriAction Action, string Text = "", double Number = 0, DateTime? When = null, TimeSpan? After = null, bool On = false, string Language = "");

/// <summary>
/// Türkçe düz yazıyı bilgisayar komutuna çevirir ("sesi %40 yap", "yarın 15:30'da toplantı ekle").
/// Tümü bu bilgisayarda çalışır; ağ kullanmaz. Anlaşılmayan metin <see cref="SiriAction.None"/> döner.
/// </summary>
public static partial class SiriCommands
{
    private static readonly string[] Polite = ["lutfen", "hey", "siri", "hadi", "bana", "benim", "misin", "musun", "rica", "ederim"];
    private static readonly string[] Days = ["pazar", "pazartesi", "sali", "carsamba", "persembe", "cuma", "cumartesi"];
    private static readonly string[] Months = ["ocak", "subat", "mart", "nisan", "mayis", "haziran", "temmuz", "agustos", "eylul", "ekim", "kasim", "aralik"];
    private static readonly string[] AddVerbs = ["ekle", "ekler", "olustur", "olusturur", "kaydet", "kur", "koy", "yaz", "planla", "ayarla"];
    private static readonly (string Name, string Code)[] Languages =
        [("ingilizce", "en"), ("turkce", "tr"), ("almanca", "de"), ("fransizca", "fr"), ("ispanyolca", "es"), ("italyanca", "it"), ("rusca", "ru"), ("arapca", "ar"), ("japonca", "ja"), ("korece", "ko"), ("cince", "zh-CN"), ("portekizce", "pt")];

    /// <summary>Özgün yazılışı ve sadeleştirilmiş hâli birlikte taşınan sözcük.</summary>
    private readonly record struct Word(string Raw, string F, int Start)
    {
        public int End => Start + Raw.Length;
        /// <summary>Kesme işaretinden önceki kök: "Spotify'ı" → "spotify".</summary>
        public string Root => F.IndexOfAny(['\'', '’']) is var i and > 0 ? F[..i] : F;
    }

    [GeneratedRegex(@"(?:\d,(?=\d)|[^\s,;?!""“”])+")] private static partial Regex Tokens();
    [GeneratedRegex(@"\b(\d{1,2})[:.](\d{2})\b(?!\.\d)")] private static partial Regex ClockTime();
    [GeneratedRegex(@"\b(\d{1,2})[./](\d{1,2})(?:[./](\d{4}))\b")] private static partial Regex NumericDate();
    [GeneratedRegex(@"(?:%\s*|yuzde\s+)(\d{1,3})|\b(\d{1,3})\b")] private static partial Regex Percent();
    [GeneratedRegex(@"\b(\d+(?:[.,]\d+)?|yarim|bir bucuk|iki bucuk|bir|iki|uc|dort|bes|on|on bes|yirmi|otuz|kirk bes)\s*(saniye|sn|dakika|dk|saat)(lik|likli|ligine|ye|ya|e|a|dir)?\b")] private static partial Regex Duration();

    public static SiriIntent Parse(string text, DateTime now)
    {
        var words = Tokens().Matches(text).Select(m => m.Value.TrimEnd('.', '…') is var v ? new Word(v, SearchRanker.Fold(v), m.Index) : default).Where(w => w.Raw.Length > 0 && !Polite.Contains(w.F)).ToList();
        if (words.Count == 0) return new(SearchRanker.Fold(text).Contains("siri", StringComparison.Ordinal) ? SiriAction.Hello : SiriAction.None);
        var f = string.Join(' ', words.Select(w => w.F));
        bool Has(params string[] w) => words.Any(x => w.Contains(x.F) || w.Contains(x.Root));
        bool Stem(params string[] w) => words.Any(x => w.Any(s => x.F.StartsWith(s, StringComparison.Ordinal)));
        bool Says(params string[] p) => p.Any(s => (" " + f + " ").Contains(" " + s, StringComparison.Ordinal));
        var off = Has("kapat", "kapa", "kapatir", "kapatsana", "kapansin", "kapali");
        var on = !off && (Has("ac", "acar", "acsana", "aktif", "acilsin") || Says("etkinlestir"));

        // ---- Sohbet ----
        if (words.Count <= 3)
        {
            if (Has("merhaba", "selam", "gunaydin", "naber", "nasilsin") || Says("iyi geceler", "iyi aksamlar", "iyi gunler")) return new(SiriAction.Hello);
            if (Has("tesekkurler", "tesekkur", "sagol", "sag", "eyvallah", "supersin")) return new(SiriAction.Thanks);
        }
        if (Has("kimsin", "nesin") || Says("sen kimsin", "adin ne", "yapay zeka misin")) return new(SiriAction.WhoAreYou);
        if (Has("yardim", "komutlar") || Says("neler yapabilirsin", "ne yapabilirsin", "ne yapabiliyorsun")) return new(SiriAction.Help);
        if (Stem("windows") && Has("don", "cik", "gec", "donelim") || Says("mac moddan cik", "mac modu kapat", "mac mode kapat", "mac mode'u kapat")) return new(SiriAction.ExitMacMode);

        // ---- Zaman ----
        var remind = Stem("hatirlat");
        if (Duration().Match(f) is { Success: true } d && (remind || Stem("zamanlayici", "alarm", "sayac", "kronometre", "uyar", "haber") || Says("geri sayim", "say") || Says("dakika kur", "saniye kur", "saat kur")))
        {
            var after = Span(d.Groups[1].Value, d.Groups[2].Value);
            if (after > TimeSpan.Zero && after <= TimeSpan.FromHours(24))
            {
                var label = remind ? Label(words, f, d.Index, d.Length, "sonra", "sonraya", "icinde", "sonrasina") : "";
                return new(remind ? SiriAction.Reminder : SiriAction.Timer, label, When: now + after, After: after);
            }
        }
        var add = AddVerbs.Any(v => Has(v));
        var when = When(words, f, now, out var used, out var hasTime);
        if (remind && when != null) return hasTime && when.Value.Date == now.Date ? new(SiriAction.Reminder, Title(words, used, []), When: when) : new(SiriAction.Event, Title(words, used, []), When: when, On: hasTime);
        if (Stem("takvim", "etkinlik", "randevu", "toplanti") && (add || when != null && !Has("ne", "neler", "var", "kac")) || add && when != null && !Stem("alarm"))
            return new(SiriAction.Event, Title(words, used, ["takvime", "takvimime", "takvim", "etkinlik", "etkinligi", "etkinligini", "olarak", "icin", "yeni", "bir"]), When: when ?? now.Date.AddHours(now.Hour + 1), On: hasTime || when == null);
        if (Says("saat kac", "saati soyle", "saat ne")) return new(SiriAction.Time);
        if (Says("ayin kaci", "gunlerden ne", "hangi gun", "tarih ne", "bugunun tarihi", "kacindayiz")) return new(SiriAction.Date);

        // ---- Bilgisayar ----
        var number = Percent().Match(f) is { Success: true } p ? double.Parse(p.Groups[1].Success ? p.Groups[1].Value : p.Groups[2].Value, CultureInfo.InvariantCulture) : double.NaN;
        var up = Has("artir", "arttir", "yukselt", "cogalt", "fazlalastir"); var down = Has("kis", "azalt", "dusur", "alcalt", "kisar");
        if (Has("sessiz", "sessize")) return new(SiriAction.Mute);
        if (Has("ses", "sesi", "sesini", "sesimi", "hacim"))
        {
            if (number <= 100) return new(SiriAction.Volume, Number: number);
            if (Has("tamamen", "sonuna", "maksimum", "son", "full") && !off) return new(SiriAction.Volume, Number: down ? 0 : 100);
            if (off) return new(SiriAction.Mute);
            if (up) return new(SiriAction.VolumeUp);
            if (down) return new(SiriAction.VolumeDown);
            if (on) return new(SiriAction.Unmute);
        }
        if (Stem("parlaklig", "parlaklik"))
        {
            if (number <= 100) return new(SiriAction.Brightness, Number: number);
            if (Has("maksimum", "sonuna", "tamamen", "son")) return new(SiriAction.Brightness, Number: down ? 5 : 100);
            return new(down ? SiriAction.BrightnessDown : SiriAction.BrightnessUp);
        }
        if (Has("koyu", "karanlik", "gece") && (on || off || Stem("mod", "tema", "gorunum", "gec"))) return new(SiriAction.Dark, On: !off);
        if (Has("acik", "aydinlik", "gunduz") && Stem("mod", "tema", "gorunum")) return new(SiriAction.Dark, On: false);
        if (Has("wifi", "wi-fi", "wifi'yi", "wifiyi", "kablosuz") || Has("interneti", "internet") && (on || off)) { if (on || off) return new(SiriAction.Wifi, On: on); }
        if (Stem("bluetooth", "blutut", "blutuz") && (on || off)) return new(SiriAction.Bluetooth, On: on);
        if (Stem("pil", "sarj", "batarya") && (Has("kac", "yuzde", "durum", "durumu", "var", "kaldi") || Says("ne kadar", "ne durumda"))) return new(SiriAction.Battery);
        if (Says("hangi islemci", "islemcim ne", "ne kadar ram", "kac gb ram", "bilgisayarimin ozellik", "bu mac hakkinda", "sistem bilgi", "ekran kartim")) return new(SiriAction.Computer);
        if (Has("kilitle", "kilitler")) return new(SiriAction.Lock);
        if (Has("uyut", "uykuya", "uyku") && words.Count <= 4) return new(SiriAction.Sleep);
        var machine = Stem("bilgisayar", "sistem", "mac", "pc", "makine");
        if (Says("yeniden baslat") && (machine || words.Count == 2)) return new(SiriAction.Restart);
        if (off && Has("bilgisayari", "bilgisayar", "bilgisayarimi", "sistemi", "pc'yi", "pcyi", "mac", "maci", "makineyi")) return new(SiriAction.ShutDown);
        if (Stem("cop") && Has("bosalt", "temizle", "sil")) return new(SiriAction.EmptyTrash);
        if (Says("gorsel zeka", "ekranda ne", "ekrandaki", "metni oku", "metin tara", "ekrani tara", "ekrani oku")) return new(SiriAction.Vision);
        if (Says("ekran goruntusu", "ekran resmi", "ekran al", "ekrani cek")) return new(SiriAction.Screenshot);
        if (Says("mission control", "acik pencereler", "tum pencereler", "pencereleri goster")) return new(SiriAction.MissionControl);
        if (Has("launchpad", "launchpad'i") || Says("tum uygulamalar", "uygulamalari goster", "uygulamalari ac")) return new(SiriAction.Launchpad);
        if (Says("mac mode ayar", "duvar kagidi")) return new(SiriAction.Settings);

        // ---- Medya ----
        if (Stem("muzik", "muzig", "sarki", "parca", "video") || words.Count == 1)
        {
            if (Stem("sonraki", "siradaki", "atla") || Has("gec", "degistir")) return new(SiriAction.Next);
            if (Stem("onceki")) return new(SiriAction.Previous);
            if (Has("durdur", "duraklat", "sustur", "dur")) return new(SiriAction.Pause);
            if (Says("calan", "ne caliyor", "hangi sarki", "bu sarki")) return new(SiriAction.NowPlaying);
            if (Has("oynat", "baslat", "cal", "calsana", "surdur") || Says("devam et") || Has("muzik", "muzigi") && on) return new(SiriAction.Play);
        }

        // ---- Hesap, çeviri, web ----
        if (Compute(f) is { } value) return new(SiriAction.Calculate, Number: value);
        if (Stem("cevir", "tercume"))
        {
            var lang = Languages.FirstOrDefault(l => Stem(l.Name));
            var rest = words.Where(w => !w.F.StartsWith("cevir", StringComparison.Ordinal) && !w.F.StartsWith("tercume", StringComparison.Ordinal) && w.F is not ("et" or "nasil" or "denir")
                && (lang.Name == null || !w.F.StartsWith(lang.Name, StringComparison.Ordinal))).ToList();
            if (rest.Count > 0) return new(SiriAction.Translate, Join(rest), Language: lang.Code ?? "en");
        }
        if (Languages.FirstOrDefault(l => Has(l.Name, l.Name + "si", l.Name + "de", l.Name + "'de")) is { Name: { } n } spoken && Says("ne demek", "nasil denir", "nasil soylenir", n + "si ne"))
            return new(SiriAction.Translate, Join(words.Where(w => !w.F.StartsWith(n, StringComparison.Ordinal) && w.F is not ("ne" or "demek" or "nasil" or "denir" or "soylenir" or "nedir"))), Language: spoken.Code);
        if (Has("hava", "havalar") && (Stem("nasil", "durum", "derece", "kac", "yagmur", "tahmin") || words.Count <= 3) || Says("yagmur yagacak", "kar yagacak")) return new(SiriAction.Weather, Join(words));
        var last = words[^1].F;
        if (last is "ara" or "arat" or "arar" or "googlela" || Has("internette", "google'da", "googleda", "webde", "web'de") && Has("ara", "arat", "bul", "arar"))
            return new(SiriAction.WebSearch, Join(words.Where(w => w.F is not ("ara" or "arat" or "arar" or "googlela" or "internette" or "google'da" or "googleda" or "webde" or "web'de" or "bul"))));

        // ---- Uygulamalar ----
        if (last is "ac" or "acar" or "baslat" or "calistir" or "acsana" && words.Count is > 1 and <= 6) return new(SiriAction.OpenApp, Join(words[..^1].Where(w => w.F is not ("uygulamasini" or "uygulama" or "programini"))));
        if (words[0].F is "ac" or "baslat" or "calistir" && words.Count is > 1 and <= 5) return new(SiriAction.OpenApp, Join(words[1..]));
        if (last is "kapat" or "kapatir" or "kapatsana" && words.Count is > 1 and <= 6) return new(SiriAction.CloseApp, Join(words[..^1].Where(w => w.F is not ("uygulamasini" or "uygulama" or "programini"))));
        if (Says("ne calar", "yapay zeka")) return new(SiriAction.None);
        return new(SiriAction.None);
    }

    /// <summary>Soru ya da komut gibi mi görünüyor? (Spotlight'ta "Siri'ye Sor" en üste gelsin mi)</summary>
    public static bool LooksLikeRequest(string text, DateTime now)
    {
        var f = SearchRanker.Fold(text.Trim());
        if (f.Length < 4 || !f.Contains(' ')) return f.EndsWith('?') && f.Length > 3;
        if (Parse(text, now).Action is not (SiriAction.None or SiriAction.Calculate or SiriAction.WebSearch)) return true;
        return f.EndsWith('?') || Question().IsMatch(f);
    }

    [GeneratedRegex(@"\b(ne|neden|nicin|niye|nasil|kim|kimdir|nedir|hangi|kac|nerede|nereye|mi|mu|yaz|anlat|acikla|oner|ozetle)\b")] private static partial Regex Question();

    /// <summary>"safariyi" → safariyi, safari…; ekleri atılmış aday adlar, en uzundan kısaya. Girdi sadeleştirilir.</summary>
    public static IEnumerable<string> AppNames(string spoken)
    {
        var f = SearchRanker.Fold(spoken.Trim());
        yield return f;
        if (f.IndexOfAny(['\'', '’']) is var i and > 0) yield return f[..i];
        foreach (var s in new[] { "yi", "yu", "ni", "nu", "i", "u" })
            if (f.Length > s.Length + 2 && f.EndsWith(s, StringComparison.Ordinal)) yield return f[..^s.Length];
    }

    // ---- Yardımcılar ----

    private static string Join(IEnumerable<Word> words) => string.Join(' ', words.Select(w => w.Raw)).Trim();

    private static TimeSpan Span(string n, string unit)
    {
        double v = n switch
        {
            "yarim" => .5, "bir" => 1, "iki" => 2, "uc" => 3, "dort" => 4, "bes" => 5, "on" => 10, "on bes" => 15, "yirmi" => 20, "otuz" => 30, "kirk bes" => 45, "bir bucuk" => 1.5, "iki bucuk" => 2.5,
            _ => double.TryParse(n.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? Math.Min(d, 100_000) : 0,
        };
        return unit is "saat" ? TimeSpan.FromHours(v) : unit is "saniye" or "sn" ? TimeSpan.FromSeconds(v) : TimeSpan.FromMinutes(v);
    }

    /// <summary>Süre ve "hatırlat" çıkarılınca kalan metin.</summary>
    private static string Label(List<Word> words, string f, int at, int length, params string[] drop)
    {
        var pos = 0;
        var keep = new List<Word>();
        foreach (var w in words)
        {
            var inside = pos < at + length && pos + w.F.Length > at;
            pos += w.F.Length + 1;
            if (!inside && !drop.Contains(w.F) && !w.F.StartsWith("hatirlat", StringComparison.Ordinal)) keep.Add(w);
        }
        return Capital(Join(keep));
    }

    private static string Title(List<Word> words, HashSet<int> used, string[] drop) =>
        Capital(Join(words.Where((w, i) => !used.Contains(i) && !drop.Contains(w.F) && !AddVerbs.Contains(w.F) && !w.F.StartsWith("hatirlat", StringComparison.Ordinal))));

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpper(s[0], CultureInfo.GetCultureInfo("tr-TR")) + s[1..];

    /// <summary>Cümledeki gün ve saat. Bulunan sözcükler <paramref name="used"/> kümesine yazılır.</summary>
    private static DateTime? When(List<Word> words, string f, DateTime now, out HashSet<int> used, out bool hasTime)
    {
        used = [];
        DateTime? day = null;
        TimeSpan? time = null;
        bool evening = false, morning = false;
        for (var i = 0; i < words.Count; i++)
        {
            var w = words[i].Root;
            var next = i + 1 < words.Count ? words[i + 1].Root : "";
            if (w is "bugun" or "bugune") { day = now.Date; used.Add(i); }
            else if (w is "yarin" or "yarina") { day = now.Date.AddDays(1); used.Add(i); }
            else if (w is "obur" or "ertesi" && next.StartsWith("gun", StringComparison.Ordinal)) { day = now.Date.AddDays(w == "obur" ? 2 : 1); used.Add(i); used.Add(i + 1); }
            else if (Array.FindIndex(Days, d => w == d || w == d + "ye" || w == d + "ya") is var n and >= 0)
            {
                var ahead = (n - (int)now.DayOfWeek + 7) % 7;
                day ??= now.Date.AddDays(ahead == 0 ? 7 : ahead);
                used.Add(i);
                if (next is "gunu" or "gunune") used.Add(i + 1);
            }
            else if (NumericDate().Match(w) is { Success: true } nd && Make(int.Parse(nd.Groups[3].Value), int.Parse(nd.Groups[2].Value), int.Parse(nd.Groups[1].Value)) is { } exact) { day = exact; used.Add(i); }
            else if (int.TryParse(w, out var num) && num is >= 1 and <= 31 && Array.FindIndex(Months, m => next == m || next == m + "ta" || next == m + "da") is var mo and >= 0)
            {
                day = Make(now.Year, mo + 1, num) is { } at ? at < now.Date ? at.AddYears(1) : at : null;
                used.Add(i); used.Add(i + 1);
            }
            else if (ClockTime().Match(w) is { Success: true } c && int.Parse(c.Groups[1].Value) < 24 && int.Parse(c.Groups[2].Value) < 60) { time = new TimeSpan(int.Parse(c.Groups[1].Value), int.Parse(c.Groups[2].Value), 0); used.Add(i); }
            else if (w is "saat" or "saati" && int.TryParse(next, out var h) && h < 24) { time ??= TimeSpan.FromHours(h); used.Add(i); used.Add(i + 1); }
            else if (int.TryParse(w, out h) && h < 24 && !used.Contains(i) && (words[i].F.Length > w.Length || next is "bucukta" or "bucuk")) { time ??= TimeSpan.FromHours(h); used.Add(i); } // "9'da"
            else if (w is "bucuk" or "bucukta" && time is { } t) { time = t + TimeSpan.FromMinutes(30); used.Add(i); }
            else if (w is "aksam" or "aksama" or "gece" or "ogleden") { evening = true; used.Add(i); if (w == "ogleden" && next == "sonra") used.Add(i + 1); if (next.Length <= 2 && int.TryParse(next, out h) && h < 24) { time ??= TimeSpan.FromHours(h); used.Add(i + 1); } }
            else if (w is "sabah" or "sabahleyin") { morning = true; used.Add(i); if (int.TryParse(next, out h) && h < 24) { time ??= TimeSpan.FromHours(h); used.Add(i + 1); } }
            else if (w is "saat" && used.Contains(i + 1)) used.Add(i);
        }
        // "saat 15:30" → saat sözcüğü de başlıktan düşer
        for (var i = 0; i + 1 < words.Count; i++) if (words[i].F == "saat" && used.Contains(i + 1)) used.Add(i);
        hasTime = time != null;
        if (day == null && time == null) return null;
        if (time is { } x)
        {
            if (evening && x.TotalHours is >= 1 and < 12) x += TimeSpan.FromHours(12);
            // "3'te" denince gündüz 3 kastedilir
            else if (!morning && x.Hours is >= 1 and <= 6) x += TimeSpan.FromHours(12);
            time = x;
        }
        var result = (day ?? now.Date) + (time ?? TimeSpan.FromHours(9));
        return day == null && result <= now ? result.AddDays(1) : result;
    }

    private static DateTime? Make(int y, int m, int d) => m is >= 1 and <= 12 && d >= 1 && y is > 2000 and < 2200 && d <= DateTime.DaysInMonth(y, m) ? new DateTime(y, m, d) : null;

    [GeneratedRegex(@"^(\d+(?:[.,]\d+)?)\S*\s+yuzde\s+(\d+(?:[.,]\d+)?)\S*")] private static partial Regex PercentOf();

    /// <summary>"12 çarpı 5 kaç eder", "250'nin yüzde 18'i" → sayı.</summary>
    private static double? Compute(string f)
    {
        if (!f.Any(char.IsAsciiDigit)) return null;
        double v;
        if (PercentOf().Match(f) is { Success: true } p) return Calculator.TryEvaluate($"{p.Groups[1].Value}*{p.Groups[2].Value}/100", out v) ? v : null;
        var b = new StringBuilder();
        foreach (var w in f.Split(' '))
            b.Append(w switch
            {
                "arti" => "+", "eksi" => "-", "carpi" or "kere" or "x" => "*", "bolu" => "/", "kac" or "eder" or "eder?" or "hesapla" or "nedir" or "sonucu" or "=" or "yapar" or "ne" => "", _ => w,
            });
        return Calculator.TryEvaluate(b.ToString(), out v) ? v : null;
    }
}
