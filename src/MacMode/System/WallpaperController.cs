using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using MacMode.Core;
using MacMode.Interop;

namespace MacMode.Sys;

/// <summary>Duvar kağıdını belgelenmiş IDesktopWallpaper arayüzüyle değiştirir; her ekranı ayrı yedekler.</summary>
internal static class WallpaperController
{
    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] private class DesktopWallpaperClass { }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);
        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] out string? path);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint i);
        uint GetMonitorDevicePathCount();
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out RECT r);
        void SetBackgroundColor(uint c);
        uint GetBackgroundColor();
        void SetPosition(int p);
        int GetPosition();
        void SetSlideshow(IShellItemArray items);
        [PreserveSig] int GetSlideshow(out IShellItemArray? items);
        void SetSlideshowOptions(uint options, uint tick);
        [PreserveSig] int GetSlideshowOptions(out uint options, out uint tick);
        void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitor, int direction);
        [PreserveSig] int GetStatus(out uint state);
    }

    private static readonly string[] SpotlightKeys =
    [
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers|BackgroundType",
        @"Software\Microsoft\Windows\CurrentVersion\DesktopSpotlight\Settings|EnabledState",
        @"Control Panel\Desktop|WallpaperStyle",
        @"Control Panel\Desktop|TileWallpaper",
    ];

    public static string Current()
    {
        var sb = new StringBuilder(1024);
        Native.SystemParametersInfo(Native.SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0);
        return sb.ToString();
    }

    private static T? With<T>(Func<IDesktopWallpaper, T> f)
    {
        object? o = null;
        try { o = new DesktopWallpaperClass(); return f((IDesktopWallpaper)o); }
        catch (Exception e) when (e is COMException or InvalidCastException or NotImplementedException or FileNotFoundException or ArgumentException or UnauthorizedAccessException)
        {
            Log.Error("IDesktopWallpaper", e);
            return default;
        }
        finally { if (o != null) Marshal.ReleaseComObject(o); }
    }

    public static void Capture(SessionSnapshot snap)
    {
        var w = new WallpaperSnapshot { Global = Current() };
        With(d =>
        {
            for (uint i = 0, n = d.GetMonitorDevicePathCount(); i < n; i++)
            {
                var id = d.GetMonitorDevicePathAt(i);
                if (d.GetMonitorRECT(id, out _) != 0) continue; // takılı olmayan ekran
                if (d.GetWallpaper(id, out var p) >= 0 && p != null) w.PerMonitor[id] = p;
            }
            w.Position = d.GetPosition();
            w.BackgroundColor = d.GetBackgroundColor();
            if (d.GetStatus(out var state) == 0 && (state & 2) != 0 && d.GetSlideshow(out var items) == 0 && items != null)
            {
                w.SlideshowItems = ShellItems.Paths(items);
                w.Slideshow = w.SlideshowItems.Count > 0;
                if (d.GetSlideshowOptions(out var o, out var t) == 0) { w.SlideshowOptions = o; w.SlideshowTick = t; }
            }
            return true;
        });
        // Özgün dosya silinmiş/taşınmış olabilir (temalarda sık görülür): Windows'un kendi kopyasını sakla.
        Log.Try("Duvar kağıdı kopyası", () =>
        {
            var transcoded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
            var src = File.Exists(w.Global) ? w.Global : File.Exists(transcoded) ? transcoded : null;
            if (src == null) return;
            var copy = Path.Combine(AppPaths.Data, "Backup", "wallpaper" + (src == transcoded ? ".jpg" : Path.GetExtension(src)));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(src, copy, true);
            w.BackupCopy = copy;
        });
        snap.Wallpaper = w;
        foreach (var k in SpotlightKeys) { var p = k.Split('|'); snap.Registry.Add(RegistryBackup.Capture(p[0], p[1])); }
    }

    /// <param name="primaryOnly">true ise yalnızca birincil ekranın duvar kağıdı değişir.</param>
    public static void Apply(string path, bool primaryOnly)
    {
        var done = With(d =>
        {
            string? target = null;
            if (primaryOnly)
                for (uint i = 0, n = d.GetMonitorDevicePathCount(); i < n; i++)
                {
                    var id = d.GetMonitorDevicePathAt(i);
                    if (d.GetMonitorRECT(id, out var r) == 0 && r.Left == 0 && r.Top == 0) target = id;
                }
            d.SetPosition(4); // DWPOS_FILL
            d.SetWallpaper(target, path);
            return true;
        });
        if (!done) Native.SystemParametersInfo(Native.SPI_SETDESKWALLPAPER, 0, path, 3);
    }

    public static void Restore(WallpaperSnapshot w)
    {
        string Resolve(string p) => p.Length == 0 || File.Exists(p) ? p : w.BackupCopy is { } b && File.Exists(b) ? b : p;

        var done = With(d =>
        {
            Log.Try("Konum", () => d.SetPosition(w.Position));
            Log.Try("Arka plan rengi", () => d.SetBackgroundColor(w.BackgroundColor));
            if (w.Slideshow && ShellItems.FromPaths(w.SlideshowItems) is { } items)
            {
                d.SetSlideshow(items);
                d.SetSlideshowOptions(w.SlideshowOptions, w.SlideshowTick);
                return true;
            }
            if (w.PerMonitor.Count == 0) return false;
            // Tüm ekranlarda aynı resim varsa tek çağrı yeter (hız + yeni takılan ekranlar için doğru varsayılan)
            var distinct = w.PerMonitor.Values.Distinct().ToList();
            if (distinct.Count == 1) { d.SetWallpaper(null, Resolve(distinct[0])); return true; }
            foreach (var (id, p) in w.PerMonitor) Log.Try("Ekran duvar kağıdı", () => d.SetWallpaper(id, Resolve(p)));
            return true;
        });
        if (!done) Native.SystemParametersInfo(Native.SPI_SETDESKWALLPAPER, 0, Resolve(w.Global), 3);
    }
}
