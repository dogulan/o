using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using GlassShell.Core;

namespace GlassShell.UI;

/// <summary>Segoe Fluent Icons simge kodları.</summary>
public static class Glyph
{
    public const string Play = "";
    public const string Pause = "";
    public const string Previous = "";
    public const string Next = "";
    public const string Volume = "";
    public const string Mute = "";
    public const string Music = "";
    public const string Clipboard = "";
    public const string Speaker = "";
    public const string Headphone = "";
    public const string Settings = "";
    public const string Check = "";
    public const string Delete = "";
    public const string ScreenClip = "";
    public const string Calculator = "";
    public const string TaskManager = "";
    public const string Folder = "";
    public const string Home = "";
    public const string Color = "";
    public const string Notch = "";
    public const string Dock = "";
    public const string Widget = "";
    public const string Info = "";
    public const string Game = "";
    public const string Power = "";
    public const string Monitor = "";
}

/// <summary>Kodla arayüz kurmak için küçük yardımcılar.</summary>
public static class Ui
{
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");

    /// <summary>UI/Controls.xaml stillerini yükler. Hata olursa varsayılan WPF görünümüyle devam eder.</summary>
    public static void LoadStyles(Application app)
    {
        try
        {
            using var s = typeof(Ui).Assembly.GetManifestResourceStream("GlassShell.Controls.xaml")
                          ?? throw new FileNotFoundException("GlassShell.Controls.xaml gömülü kaynağı yok");
            var dict = (ResourceDictionary)XamlReader.Load(s);
            app.Resources.MergedDictionaries.Add(dict);
        }
        catch (Exception ex)
        {
            Log.Error("Stiller yüklenemedi", ex);
        }
    }

    public static Style? Style(string key) => Application.Current.TryFindResource(key) as Style;

    public static TextBlock Text(string text, double size = 13, FontWeight? weight = null, string brush = "Glass.Fg")
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontFamily = TextFont,
            FontWeight = weight ?? FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return tb;
    }

    public static TextBlock Icon(string glyph, double size = 14, string brush = "Glass.Fg")
    {
        var tb = new TextBlock
        {
            Text = glyph,
            FontFamily = IconFont,
            FontSize = size,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return tb;
    }

    public static Button IconButton(string glyph, string tooltip, Action onClick, string style = "IconButton")
    {
        var b = new Button { Content = glyph, ToolTip = tooltip, Style = Style(style) };
        System.Windows.Automation.AutomationProperties.SetName(b, tooltip);
        b.Click += (_, _) => onClick();
        return b;
    }

    public static Button PillButton(string text, Action onClick, string style = "PillButton")
    {
        var b = new Button { Content = text, Style = Style(style) };
        b.Click += (_, _) => onClick();
        return b;
    }

    public static Slider Slider(double min, double max, double value)
        => new() { Minimum = min, Maximum = max, Value = value, Style = Style("GlassSlider"), VerticalAlignment = VerticalAlignment.Center };

    public static CheckBox Toggle(string label, bool value, Action<bool> onChange)
    {
        var cb = new CheckBox { Content = label, IsChecked = value, Style = Style("ToggleSwitch") };
        cb.Checked += (_, _) => onChange(true);
        cb.Unchecked += (_, _) => onChange(false);
        return cb;
    }

    public static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush(ThemeManager.Parse(hex, Colors.Gray));
        b.Freeze();
        return b;
    }

    /// <summary>Dosya, klasör, exe veya "ms-settings:" gibi bir URI'yi Windows kabuğuyla açar.</summary>
    public static void Launch(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Error($"Açılamadı: {target}", ex); }
    }

    public static string FormatTime(TimeSpan t)
        => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    /// <summary>Basit "Ctrl+Alt+N" metnini RegisterHotKey parametrelerine çevirir.</summary>
    public static bool TryParseHotkey(string text, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl": case "control": modifiers |= Interop.Native.MOD_CONTROL; break;
                case "alt": modifiers |= Interop.Native.MOD_ALT; break;
                case "shift": modifiers |= Interop.Native.MOD_SHIFT; break;
                case "win": modifiers |= Interop.Native.MOD_WIN; break;
                default:
                    var kc = new System.Windows.Input.KeyConverter();
                    try
                    {
                        if (kc.ConvertFromInvariantString(raw) is System.Windows.Input.Key key)
                            vk = (uint)System.Windows.Input.KeyInterop.VirtualKeyFromKey(key);
                    }
                    catch { return false; }
                    break;
            }
        }
        return vk != 0;
    }
}
