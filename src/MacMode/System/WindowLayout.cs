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

    public static void Restore(List<WindowMove> windows, int limit)
    {
        foreach (var w in windows)
        {
            if (Rect((IntPtr)w.Hwnd) is not { } now || !w.ShouldRestore(now, limit)) continue;
            var b = w.Before;
            Native.SetWindowPos((IntPtr)w.Hwnd, IntPtr.Zero, b[0], b[1], b[2] - b[0], b[3] - b[1], Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | AsyncWindowPos);
        }
    }
}
