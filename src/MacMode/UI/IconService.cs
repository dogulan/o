using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>
/// Uygulama → ikon. Sıra: kullanıcının kendi PNG'si, çizilmiş macOS ikonu, uygulamanın squircle'a oturtulmuş kendi ikonu.
/// </summary>
internal static class IconService
{
    private static readonly Dictionary<string, WeakReference<ImageSource>> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly (string Icon, string[] Match)[] Rules =
    [
        ("finder", ["explorer.exe", "microsoft.windows.explorer"]),
        ("settings", ["windows.immersivecontrolpanel", "systemsettings.exe", "control.exe", "microsoft.windows.controlpanel"]),
        ("notes", ["notepad.exe", "microsoft.windowsnotepad", "microsoft.microsoftstickynotes"]),
        ("calendar", ["microsoft.windowscalendar", "windowslive.calendar"]),
        ("mail", ["microsoft.windowscommunicationsapps", "microsoft.outlookforwindows", "windowslive.mail"]),
        ("photos", ["microsoft.windows.photos"]),
        ("music", ["microsoft.zunemusic", "wmplayer.exe", "applemusic"]),
        ("terminal", ["microsoft.windowsterminal", "windowsterminal.exe", "\\cmd.exe", "\\powershell.exe", "\\pwsh.exe", "conhost.exe"]),
        ("calculator", ["microsoft.windowscalculator", "\\calc.exe"]),
        ("store", ["microsoft.windowsstore"]),
        ("clock", ["microsoft.windowsalarms"]),
        ("camera", ["microsoft.windowscamera"]),
        ("activity", ["taskmgr.exe", "\\perfmon.exe"]),
        ("maps", ["microsoft.windowsmaps"]),
        ("preview", ["microsoft.paint", "mspaint.exe", "microsoft.screensketch", "snippingtool.exe"]),
        ("messages", ["microsoft.yourphone"]),
    ];

    public static string? ArtFor(params string?[] ids)
    {
        foreach (var (icon, match) in Rules)
            foreach (var id in ids)
                if (id != null && match.Any(m => id.Contains(m, StringComparison.OrdinalIgnoreCase))) return icon;
        return null;
    }

    /// <summary>%LOCALAPPDATA%\MacMode\Icons\ad.png</summary>
    public static ImageSource? Custom(string name)
    {
        var slug = SearchRanker.Fold(name).Replace(' ', '-');
        if (slug.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        var p = Path.Combine(AppPaths.CustomIcons, slug + ".png");
        if (!File.Exists(p)) return null;
        ImageSource? r = null;
        Log.Try("Özel ikon", () =>
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = 256;
            b.UriSource = new Uri(p);
            b.EndInit();
            b.Freeze();
            r = b;
        });
        return r;
    }

    public static ImageSource Named(string name) => Custom(name) ?? IconArt.Get(name);

    /// <summary>İkonu arka planda çıkarır, arayüz iş parçacığında uygular.</summary>
    public static async void Load(AppEntry a, Action<ImageSource> apply)
    {
        try
        {
            if (Custom(a.Name) is { } c) { apply(c); return; }
            if (ArtFor(a.Aumid, a.Exe, a.ParsingName) is { } art) { apply(Named(art)); return; }
            if (Cache.TryGetValue(a.Id, out var w) && w.TryGetTarget(out var hit)) { apply(hit); return; }
            var made = await Task.Run(() =>
            {
                // Kısayolun hedefi silinmiş ya da ikonu kayıpsa kabuk boş beyaz bir belge verir: programın kendisine bak
                if (IsBlankDocument(a.ParsingName))
                    return a.Exe != null && File.Exists(a.Exe) && !IsBlankDocument(a.Exe) ? Extract(a.Exe, 192) : default;
                var big = Extract(a.ParsingName, 192);
                if (big.Bitmap != null && !big.Shape.Sparse) return big;
                var small = Extract(a.ParsingName, 48);
                return small.Bitmap == null || small.Shape.Sparse ? Extract(a.ParsingName, 32) : small;
            });
            var img = made is var (bmp, shape) && bmp != null
                ? IconArt.Plate(bmp, new Rect(shape.X, shape.Y, shape.Width, shape.Height), shape.FullBleed, shape.Light)
                : IconArt.Get("generic");
            Cache[a.Id] = new(img);
            apply(img);
        }
        catch (Exception e) { Log.Error("İkon: " + a.Name, e); apply(IconArt.Get("generic")); }
    }

    /// <summary>Dock öğesinin ikonu.</summary>
    public static void Dock(DockItem item, Action<ImageSource> apply, bool trashFull = false)
    {
        var named = item.Kind switch
        {
            DockKind.Finder => "finder", DockKind.Launchpad => "launchpad", DockKind.Browser => "browser", DockKind.Settings => "settings", DockKind.Downloads => "folder",
            DockKind.Trash => trashFull ? "trash-full" : "trash", _ => null,
        };
        if (named != null) apply(Named(named));
        else if (item.Entry is { } e) Load(e, apply);
    }

    /// <summary>Belgenin Windows'taki ikonu (Spotlight sonuçları).</summary>
    public static async void LoadFile(string path, bool folder, Action<ImageSource> apply)
    {
        if (folder) { apply(Named("folder")); return; }
        try { apply((await Task.Run(() => Extract(path, 64))).Bitmap ?? IconArt.Get("generic")); }
        catch (Exception e) { Log.Error("Dosya ikonu", e); }
    }

    private static readonly object BlankGate = new();
    private static byte[]? _blank;

    /// <summary>Windows'un "bilinmeyen dosya" ikonu mu?</summary>
    private static bool IsBlankDocument(string parsingName)
    {
        static byte[]? Hash(string name) => Extract(name, 48).Bitmap is { } b ? System.Security.Cryptography.SHA256.HashData(Glass.Pixels(b, out _, out _)) : null;
        lock (BlankGate) // ikonlar paralel yüklenir; deneme dosyasını tek iş parçacığı yazsın
        if (_blank == null)
        {
            var probe = Path.Combine(AppPaths.Data, "bos.macmodeikon");
            Log.Try("Boş ikon", () => { File.WriteAllText(probe, ""); _blank = Hash(probe); File.Delete(probe); });
            _blank ??= [];
        }
        return _blank.Length > 0 && Hash(parsingName) is { } h && h.AsSpan().SequenceEqual(_blank);
    }

    private static (BitmapSource? Bitmap, IconShape Shape) Extract(string parsingName, int size)
    {
        if (ShellItems.Parse(parsingName) is not IShellItemImageFactory f) return default;
        // SIIGBF_ICONONLY | SIIGBF_SCALEUP: önizleme değil, uygulama ikonu
        if (f.GetImage(new SIZE { cx = size, cy = size }, 0x4 | 0x100, out var h) != 0 && f.GetImage(new SIZE { cx = size, cy = size }, 0x4, out h) != 0) return default;
        try
        {
            if (Native.GetObject(h, Marshal.SizeOf<Native.BITMAP>(), out var bm) == 0 || bm.bmWidth <= 0) return default;
            int w = bm.bmWidth, hh = Math.Abs(bm.bmHeight);
            var px = new byte[w * hh * 4];
            var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -hh, biPlanes = 1, biBitCount = 32 };
            var dc = Native.GetDC(IntPtr.Zero);
            var ok = Native.GetDIBits(dc, h, 0, (uint)hh, px, ref bi, 0);
            _ = Native.ReleaseDC(IntPtr.Zero, dc);
            if (ok == 0) return default;
            var hasAlpha = false;
            for (var i = 3; i < px.Length && !hasAlpha; i += 4) hasAlpha = px[i] != 0;
            if (!hasAlpha) for (var i = 3; i < px.Length; i += 4) px[i] = 255;
            var b = BitmapSource.Create(w, hh, 96, 96, PixelFormats.Pbgra32, null, px, w * 4); // kabuk önceden çarpılmış verir
            b.Freeze();
            return (b, IconShape.Analyze(px, w, hh));
        }
        finally { Native.DeleteObject(h); }
    }
}
