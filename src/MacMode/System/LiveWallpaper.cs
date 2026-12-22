using MacMode.Core;
using MacMode.Interop;

namespace MacMode.Sys;

/// <summary>
/// Wallpaper Engine, Lively gibi hareketli duvar kağıdı programları resmi değiştirmez; masaüstünün arkasına kendi
/// pencerelerini koyar. Windows'un duvar kağıdı değişse bile üstte onlar görünür.
/// </summary>
internal static class LiveWallpaper
{
    /// <summary>Masaüstü katmanına yerleşmiş, Explorer'a ait olmayan ve bir ekranı büyük ölçüde kaplayan pencereler.</summary>
    public static List<IntPtr> Find()
    {
        Native.GetWindowThreadProcessId(Native.FindWindow("Progman", null), out var shell);
        var roots = new List<IntPtr>();
        Native.EnumWindows((h, _) => { if (Native.ClassName(h) is "Progman" or "WorkerW") roots.Add(h); return true; }, IntPtr.Zero);
        var found = new List<IntPtr>();
        foreach (var root in roots)
            Native.EnumChildWindows(root, (h, _) =>
            {
                Native.GetWindowThreadProcessId(h, out var pid);
                if (pid != shell && Native.IsWindowVisible(h) && !found.Contains(Native.GetAncestor(h, 1)) && Large(h)) found.Add(h);
                return true;
            }, IntPtr.Zero);
        return found;
    }

    private static bool Large(IntPtr h)
    {
        if (!Native.GetWindowRect(h, out var r) || Monitors.Get(Native.MonitorFromWindow(h, 2)) is not { } m) return false;
        return (long)r.Width * r.Height >= (long)m.Bounds.Width * m.Bounds.Height * 6 / 10;
    }

    /// <summary>Gizler ve çıkışta geri gösterilebilmeleri için oturuma yazar.</summary>
    public static void Hide()
    {
        var list = Find();
        if (list.Count == 0) return;
        SystemState.Update(s => s.HiddenWindows = [.. s.HiddenWindows.Union(list.Select(h => (long)h))]);
        foreach (var h in list) Native.ShowWindowAsync(h, Native.SW_HIDE);
        Log.Info($"Hareketli duvar kağıdı gizlendi ({list.Count} pencere)");
    }

    public static void Show(IEnumerable<long> windows)
    {
        foreach (var h in windows) if (Native.IsWindow((IntPtr)h)) Native.ShowWindowAsync((IntPtr)h, Native.SW_SHOWNA);
    }

    /// <summary>Hareketli duvar kağıdının o anki karesi (cam rengi için).</summary>
    public static (byte[] Pixels, int W, int H)? Snapshot()
    {
        foreach (var h in Find())
        {
            if (!Native.GetWindowRect(h, out var r) || ScreenGrab.Window(h, r.Width, r.Height) is not { } px) continue;
            var sum = 0L;
            for (var i = 0; i < px.Length; i += 4004) sum += px[i] + px[i + 1] + px[i + 2];
            if (sum > 0) return (px, r.Width, r.Height); // bazı programlar kendini kopyalatmaz: simsiyah gelir
        }
        return null;
    }
}
