using System.Runtime.InteropServices;

namespace MacMode.Interop;

public sealed record MonitorInfo(IntPtr Handle, RECT Bounds, RECT Work, bool Primary, double Scale, string Device)
{
    public int Px(double dip) => (int)Math.Round(dip * Scale);
    public double WidthDip => Bounds.Width / Scale;
    public double HeightDip => Bounds.Height / Scale;
}

public static class Monitors
{
    /// <summary>Birincil ekran her zaman ilk sıradadır.</summary>
    public static List<MonitorInfo> All()
    {
        var list = new List<MonitorInfo>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, _, _, _) => { if (Get(m) is { } i) list.Add(i); return true; }, IntPtr.Zero);
        return [.. list.OrderByDescending(m => m.Primary)];
    }

    public static MonitorInfo? Get(IntPtr handle)
    {
        var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
        if (!Native.GetMonitorInfo(handle, ref mi)) return null;
        double scale = 1;
        try { if (Native.GetDpiForMonitor(handle, 0, out var dx, out _) == 0) scale = dx / 96.0; } catch (DllNotFoundException) { }
        return new MonitorInfo(handle, mi.rcMonitor, mi.rcWork, (mi.dwFlags & 1) != 0, scale, mi.szDevice);
    }

    public static MonitorInfo Primary() => All().First();

    public static MonitorInfo FromCursor()
    {
        Native.GetCursorPos(out var p);
        return Get(Native.MonitorFromPoint(p, 1)) ?? Primary();
    }
}
