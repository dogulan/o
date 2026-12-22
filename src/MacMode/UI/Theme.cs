using System.Windows.Media;
using MacMode.Core;
using Microsoft.Win32;

namespace MacMode.UI;

/// <summary>Açık/koyu macOS renkleri. Menü ve paneller açılırken güncel değeri okur.</summary>
internal static class Theme
{
    // İlk sırada kalmalı: aşağıdaki statik fırçalar bunu kullanır.
    private static readonly Dictionary<uint, SolidColorBrush> Cache = [];

    /// <summary>Inter: SF Pro'ya en yakın açık lisanslı yazı tipi (SF Pro'nun Windows'ta dağıtımı yasaktır).</summary>
    public static readonly FontFamily Font = new(new Uri("pack://application:,,,/MacMode;component/"), "./Assets/Fonts/#Inter, Segoe UI");

    /// <summary>Apple logosu (Simple Icons, CC0).</summary>
    public static readonly Geometry AppleLogo = Frozen("M12.152 6.896c-.948 0-2.415-1.078-3.96-1.04-2.04.027-3.91 1.183-4.961 3.014-2.117 3.675-.546 9.103 1.519 12.09 1.013 1.454 2.208 3.09 3.792 3.039 1.52-.065 2.09-.987 3.935-.987 1.831 0 2.35.987 3.96.948 1.637-.026 2.676-1.48 3.676-2.948 1.156-1.688 1.636-3.325 1.662-3.415-.039-.013-3.182-1.221-3.22-4.857-.026-3.04 2.48-4.494 2.597-4.559-1.429-2.09-3.623-2.324-4.39-2.376-2-.156-3.675 1.09-4.61 1.09zM15.53 3.83c.843-1.012 1.4-2.427 1.245-3.83-1.207.052-2.662.805-3.532 1.818-.78.896-1.454 2.338-1.273 3.714 1.338.104 2.715-.688 3.559-1.701");

    public static bool Dark { get; private set; }

    public static void Refresh(Appearance a) => Dark = a switch
    {
        Appearance.Dark => true,
        Appearance.Light => false,
        _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0,
    };

    public static Brush Text => Dark ? B(0xF2FFFFFF) : B(0xE6000000);
    public static Brush SubText => Dark ? B(0xA6FFFFFF) : B(0x99000000);
    public static Brush Disabled => Dark ? B(0x4DFFFFFF) : B(0x42000000);
    public static Brush PanelTint => Dark ? B(0xB01E1E22) : B(0xCCF4F4F6);
    public static Brush PanelSolid => Dark ? B(0xFF242428) : B(0xFFF2F2F4);
    public static Brush Card => Dark ? B(0x24FFFFFF) : B(0x8CFFFFFF);
    public static Brush CardHover => Dark ? B(0x38FFFFFF) : B(0xC8FFFFFF);
    public static Brush Hairline => Dark ? B(0x33FFFFFF) : B(0x26000000);
    public static Brush EdgeLight => Dark ? B(0x40FFFFFF) : B(0x99FFFFFF);
    public static readonly Brush Accent = B(0xFF0A7AFF);
    public static readonly Brush White = B(0xFFFFFFFF);

    public static SolidColorBrush B(uint argb)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(argb, out var b)) return b;
            b = new SolidColorBrush(C(argb));
            b.Freeze();
            return Cache[argb] = b;
        }
    }

    public static Color C(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    public static Geometry Frozen(string path) { var g = Geometry.Parse(path); g.Freeze(); return g; }
}
