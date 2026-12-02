using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace GlassShell.Core;

public sealed record ThemePreset(string Name, string Tint, string Accent, string Foreground, double TintOpacity);

/// <summary>
/// Tema renklerini Application.Resources içine DynamicResource fırçaları olarak koyar.
/// Tüm arayüz bu anahtarlara bağlı olduğundan tema değişince her şey anında güncellenir.
/// Yeni bir tema eklemek için <see cref="Presets"/> listesine bir satır eklemek yeterli.
/// </summary>
public static class ThemeManager
{
    public static readonly IReadOnlyList<ThemePreset> Presets = new[]
    {
        new ThemePreset("Gece",       "#14161C", "#7AA2FF", "#F2F4F8", 0.55),
        new ThemePreset("Grafit",     "#1E1E1E", "#E6E6E6", "#F5F5F5", 0.60),
        new ThemePreset("Okyanus",    "#0A2533", "#4FD1C5", "#EAFBFF", 0.55),
        new ThemePreset("Gün Batımı", "#2A1420", "#FF8A65", "#FFF1EC", 0.55),
        new ThemePreset("Orman",      "#12211A", "#7BD88F", "#EEFAF1", 0.55),
        new ThemePreset("Lavanta",    "#1D1830", "#B69CFF", "#F4F0FF", 0.55),
        new ThemePreset("Buz",        "#EEF2F7", "#2563EB", "#10141B", 0.50),
    };

    public static readonly IReadOnlyList<string> AccentSwatches = new[]
    {
        "#7AA2FF", "#4FD1C5", "#7BD88F", "#FFD166", "#FF8A65", "#FF6B9A", "#B69CFF", "#E6E6E6",
    };

    /// <summary>Tema değiştiğinde (DWM bulanıklığını yeniden uygulamak için) tetiklenir.</summary>
    public static event Action<ThemeSettings>? ThemeChanged;

    public static Color Parse(string hex, Color fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return fallback; }
    }

    public static Color WithAlpha(Color c, double a) => Color.FromArgb((byte)Math.Clamp(a * 255, 0, 255), c.R, c.G, c.B);

    public static void ApplyPreset(ThemeSettings t, ThemePreset p)
    {
        t.Preset = p.Name;
        t.Tint = p.Tint;
        t.Accent = p.Accent;
        t.Foreground = p.Foreground;
        t.TintOpacity = p.TintOpacity;
    }

    public static void Apply(ThemeSettings t)
    {
        var res = Application.Current.Resources;
        var tint = Parse(t.Tint, Color.FromRgb(0x14, 0x16, 0x1C));
        var fg = Parse(t.Foreground, Colors.White);
        var accent = Parse(t.Accent, Color.FromRgb(0x7A, 0xA2, 0xFF));
        bool lightGlass = Luma(tint) > 0.6;

        // Cam yüzeyinin WPF tarafındaki rengi, seçilen bulanıklık moduna göre değişir:
        // Acrylic ve Ultra Performans'ta renklendirmeyi DWM yapar, biz sadece hafif bir parlaklık ekleriz.
        // Klasik Blur renk almadığı için tonu WPF verir.
        double surfaceAlpha = t.Backdrop switch
        {
            BackdropMode.Acrylic => 0.08,
            BackdropMode.Blur => Math.Clamp(t.TintOpacity, 0.15, 0.95),
            _ => Math.Clamp(0.62 + t.TintOpacity * 0.35, 0.6, 0.98), // Ultra Performans: rengi WPF çizer
        };

        Set(res, "Glass.Surface", WithAlpha(tint, surfaceAlpha));
        Set(res, "Glass.Fg", fg);
        Set(res, "Glass.FgDim", WithAlpha(fg, 0.68));
        Set(res, "Glass.FgFaint", WithAlpha(fg, 0.40));
        Set(res, "Glass.Hover", WithAlpha(fg, 0.10));
        Set(res, "Glass.Pressed", WithAlpha(fg, 0.18));
        Set(res, "Glass.Stroke", WithAlpha(lightGlass ? Colors.Black : Colors.White, lightGlass ? 0.10 : 0.14));
        Set(res, "Glass.Track", WithAlpha(fg, 0.20));
        Set(res, "Glass.Accent", accent);
        Set(res, "Glass.AccentSoft", WithAlpha(accent, 0.22));
        Set(res, "Glass.OnAccent", Luma(accent) > 0.55 ? Color.FromRgb(0x10, 0x12, 0x16) : Colors.White);

        // Ayarlar penceresi (normal pencere) için opak tonlar
        var winBg = lightGlass ? Color.FromRgb(0xF3, 0xF5, 0xF8) : Blend(tint, Color.FromRgb(0x10, 0x11, 0x14), 0.5);
        Set(res, "Window.Bg", winBg);
        Set(res, "Window.Card", lightGlass ? Colors.White : Blend(winBg, Colors.White, 0.05));
        Set(res, "Window.Sidebar", lightGlass ? Color.FromRgb(0xE9, 0xED, 0xF2) : Blend(winBg, Colors.Black, 0.25));

        ThemeChanged?.Invoke(t);
    }

    public static bool IsLight(ThemeSettings t) => Luma(Parse(t.Tint, Colors.Black)) > 0.6;

    private static void Set(ResourceDictionary res, string key, Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        res[key] = b;
    }

    private static double Luma(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    private static Color Blend(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t),
        (byte)(a.B + (b.B - a.B) * t));
}
