using System.Text.Json.Serialization;

namespace GlassShell.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BackdropMode
{
    /// <summary>Windows yerel Acrylic bulanıklık (en güzel).</summary>
    Acrylic,
    /// <summary>Daha hafif klasik bulanıklık.</summary>
    Blur,
    /// <summary>Ultra Performans: bulanıklık yok, düz yarı saydam renk.</summary>
    Solid,
}

/// <summary>%AppData%\GlassShell\settings.json içine kaydedilen tüm ayarlar.</summary>
public sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public GeneralSettings General { get; set; } = new();
    public ThemeSettings Theme { get; set; } = new();
    public NotchSettings Notch { get; set; } = new();
    public DockSettings Dock { get; set; } = new();
    public WidgetSettings Widgets { get; set; } = new();
}

public sealed class GeneralSettings
{
    public bool AutoStart { get; set; }
    /// <summary>Tam ekran oyun/uygulama algılanınca her şeyi uyut.</summary>
    public bool GameModeEnabled { get; set; } = true;
    /// <summary>Tam ekran kontrol sıklığı (ms). Ön plan değişimi zaten anında yakalanır.</summary>
    public int GameModePollMs { get; set; } = 2000;
    /// <summary>Acil çıkış kısayolu: her şeyi kapatır ve Windows'u orijinal hâline döndürür.</summary>
    public string PanicHotkey { get; set; } = "Ctrl+Alt+Shift+End";
}

public sealed class ThemeSettings
{
    public string Preset { get; set; } = "Gece";
    public BackdropMode Backdrop { get; set; } = BackdropMode.Acrylic;
    /// <summary>Camın ana rengi (#RRGGBB).</summary>
    public string Tint { get; set; } = "#14161C";
    /// <summary>Camın renk yoğunluğu 0..1 (düşük = daha saydam).</summary>
    public double TintOpacity { get; set; } = 0.55;
    public string Accent { get; set; } = "#7AA2FF";
    public string Foreground { get; set; } = "#F2F4F8";
}

public sealed class NotchSettings
{
    public bool Enabled { get; set; } = true;
    public int MonitorIndex { get; set; } = 0;
    public double CollapsedWidth { get; set; } = 200;
    public double CollapsedHeight { get; set; } = 32;
    public double ExpandedWidth { get; set; } = 480;
    public double ExpandedHeight { get; set; } = 216;
    public int HoverDelayMs { get; set; } = 120;
    public int CollapseDelayMs { get; set; } = 350;
    /// <summary>Yeni şarkı başladığında çentik kısa süre genişleyip şarkıyı gösterir.</summary>
    public bool PeekOnTrackChange { get; set; } = true;
    public string Hotkey { get; set; } = "Ctrl+Alt+N";
}

// Faz 2 ve 3'te doldurulacak.
public sealed class DockSettings
{
    public bool Enabled { get; set; }
}

public sealed class WidgetSettings
{
    public bool SystemMonitor { get; set; }
    public bool Calendar { get; set; }
    public bool QuickLaunch { get; set; }
    public int SensorIntervalMs { get; set; } = 2000;
}
