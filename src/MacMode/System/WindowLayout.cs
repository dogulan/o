using System.Diagnostics;
using MacMode.Core;
using MacMode.Interop;

namespace MacMode.Sys;

/// <summary>Açık pencerelerin konum yedeği. Büyütülmüş pencereleri Windows kendisi yeniden yerleştirir; onlara dokunulmaz.</summary>
internal static class WindowLayout
{
    private const uint AsyncWindowPos = 0x4000; // yanıt vermeyen uygulama çıkışı geciktirmesin

    private static int[]? Rect(IntPtr h) =>
        Native.IsWindowVisible(h) && !Native.IsIconic(h) && !Native.IsZoomed(h) && Native.GetWindowRect(h, out var r) ? [r.Left, r.Top, r.Right, r.Bottom] : null;

    public static List<WindowMove> Capture()
    {
        var list = new List<WindowMove>();
        Native.EnumWindows((h, _) =>
        {
            const long skip = Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            if ((Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE) & skip) == 0 && !WindowTracker.IsDesktop(h) && !Native.IsCloaked(h) && Rect(h) is { } r) list.Add(new(h, r));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>Kayma bittikten sonraki konumları kaydeder; böylece kullanıcının sonradan taşıdığı pencereler ayırt edilir.</summary>
    public static void Measure(SessionSnapshot s) =>
        s.Windows = [.. s.Windows.Select(w => w with { After = Rect((IntPtr)w.Hwnd) ?? [] })];

    /// <summary>
    /// Her pencerenin çıkışta duracağı yer: bizim yüzümüzden kaydıysa eski yeri, kullanıcı taşıdıysa şimdiki yeri.
    /// Ayrılan alan boşaltılmadan önce çağrılmalıdır; sonra hangi kaymanın kime ait olduğu anlaşılamaz.
    /// </summary>
    public static List<(IntPtr Hwnd, int[] Target)> Plan(List<WindowMove> windows, int limit)
    {
        var plan = new List<(IntPtr, int[])>();
        foreach (var w in windows)
            if (Rect((IntPtr)w.Hwnd) is { } now) plan.Add(((IntPtr)w.Hwnd, w.Target(now, limit)));
        return plan;
    }

    /// <summary>
    /// Pencereleri yerine koyar ve orada tutar: çalışma alanı değişince Windows, ekrandan taşan pencereleri
    /// (eskiden de taşıyor olsalar bile) içeri çeker ve bunu biz bittikten sonra da yapabilir.
    /// </summary>
    public static void Hold(List<(IntPtr Hwnd, int[] Target)> plan, int quietMs = 300, int maxMs = 700)
    {
        if (plan.Count == 0) return;
        var clock = Stopwatch.StartNew();
        long last = 0;
        var moves = 0;
        while (clock.ElapsedMilliseconds < maxMs && clock.ElapsedMilliseconds - last < quietMs)
        {
            for (var i = plan.Count - 1; i >= 0; i--)
            {
                var (h, t) = plan[i];
                if (Rect(h) is not { } now || now.SequenceEqual(t)) continue;
                if (!Native.SetWindowPos(h, IntPtr.Zero, t[0], t[1], t[2] - t[0], t[3] - t[1], Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | AsyncWindowPos))
                {
                    plan.RemoveAt(i); // yönetici olarak çalışan pencere: Windows izin vermez, bekleme
                    continue;
                }
                last = clock.ElapsedMilliseconds;
                if (moves++ < 12) Log.Info($"Pencere yerine alındı ({last} ms): {string.Join(',', now)} -> {string.Join(',', t)}");
            }
            Thread.Sleep(20);
        }
    }
}
