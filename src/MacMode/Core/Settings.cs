using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MacMode.Core;

public enum MonitorMode { All, Primary }
public enum MinimizeEffect { Genie, Scale, Windows }
public enum StartKey { Launchpad, Spotlight, Windows }
public enum Appearance { Auto, Light, Dark }

/// <summary>%LOCALAPPDATA%\MacMode\settings.json</summary>
public sealed class Settings
{
    public bool BootAnimation { get; set; } = true;
    public bool StartupChime { get; set; } = true;
    public MonitorMode Monitors { get; set; } = MonitorMode.All;
    public Appearance Appearance { get; set; } = Appearance.Auto;
    /// <summary>Liquid Glass: 0 = ultra şeffaf, 1 = tamamen renkli.</summary>
    public double GlassTint { get; set; } = .5;

    public bool MenuBarBackground { get; set; }
    public bool BatteryPercent { get; set; }
    public bool MenuSound { get; set; }
    public bool MenuBluetooth { get; set; }
    public bool MenuSpotlight { get; set; }

    /// <summary>Soru gibi görünen metinde Spotlight'ın en iyi sonucu "Siri'ye Sor" olsun.</summary>
    public bool SiriFirst { get; set; } = true;

    public bool ChangeWallpaper { get; set; } = true;
    /// <summary>Gömülü duvar kağıdı adı ya da bir resim dosyasının tam yolu.</summary>
    public string Wallpaper { get; set; } = "AltinKapi";
    public bool ChangeCursors { get; set; } = true;
    /// <summary>false = siyah kenarlı beyaz, true = macOS'un beyaz kenarlı siyah imleci.</summary>
    public bool BlackCursor { get; set; }
    public bool SystemSounds { get; set; } = true;
    public bool VolumePop { get; set; } = true;

    public double DockIconSize { get; set; } = 52;
    public double DockMagnification { get; set; } = 1.7;
    public bool DockAutoHide { get; set; }
    /// <summary>null = ilk açılışta yüklü uygulamalara göre otomatik doldurulur.</summary>
    public List<string>? DockPinned { get; set; }

    public MinimizeEffect MinimizeEffect { get; set; } = MinimizeEffect.Genie;
    /// <summary>Win tuşu neyi açar</summary>
    public StartKey StartKey { get; set; } = StartKey.Launchpad;
    /// <summary>Alt+Tab: macOS uygulama değiştiricisi</summary>
    public bool AppSwitcher { get; set; } = true;
    /// <summary>Win+Tab: Mission Control</summary>
    public bool MissionControl { get; set; } = true;
    /// <summary>Ses tuşlarında macOS göstergesi</summary>
    public bool VolumeHud { get; set; } = true;

    public bool TrafficLights { get; set; } = true;
    public bool GameMode { get; set; } = true;
    public bool Installed { get; set; }
    /// <summary>Ayar dosyasının sürümü; eski dosyada yoktur (0).</summary>
    public int Schema { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() { Schema = 2; return JsonSerializer.Serialize(this, Options); }

    public static Settings FromJson(string json)
    {
        var s = JsonSerializer.Deserialize<Settings>(json, Options) ?? new Settings();
        s.DockIconSize = double.IsFinite(s.DockIconSize) ? Math.Clamp(s.DockIconSize, 32, 96) : 52;
        s.DockMagnification = double.IsFinite(s.DockMagnification) ? Math.Clamp(s.DockMagnification, 1, 2.5) : 1.7;
        s.GlassTint = double.IsFinite(s.GlassTint) ? Math.Clamp(s.GlassTint, 0, 1) : .5;
        s.Wallpaper ??= "AltinKapi";
        // 1.x'in varsayılan duvar kağıdını kullananlar yenisine geçer; kendi seçtiği resme dokunulmaz
        if (s.Schema < 2 && s.Wallpaper == "Alacakaranlik") s.Wallpaper = "AltinKapi";
        s.DockPinned?.RemoveAll(string.IsNullOrWhiteSpace);
        return s;
    }

    public static Settings Load(string path)
    {
        try { return File.Exists(path) ? FromJson(File.ReadAllText(path)) : new Settings(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new Settings(); }
    }

    public void Save(string path) => AtomicFile.Write(path, ToJson());
}

/// <summary>Yarım yazılmış dosya bırakmaz: önce geçici dosya, sonra yer değiştirme.</summary>
public static class AtomicFile
{
    public static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
        using (var w = new StreamWriter(fs))
        {
            w.Write(content);
            w.Flush();
            fs.Flush(flushToDisk: true); // elektrik kesintisine karşı
        }
        File.Move(tmp, path, overwrite: true);
    }
}
