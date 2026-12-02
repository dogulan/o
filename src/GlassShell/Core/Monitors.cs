using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using GlassShell.Interop;

namespace GlassShell.Core;

public sealed record MonitorInfo(int Index, string Device, Native.RECT Bounds, Native.RECT WorkArea, bool IsPrimary)
{
    public bool IsPortrait => Bounds.Height > Bounds.Width;
    public override string ToString() =>
        $"{Index + 1}. Ekran — {Bounds.Width}×{Bounds.Height}{(IsPrimary ? " (ana)" : "")}{(IsPortrait ? " dikey" : "")}";
}

/// <summary>Bağlı monitörler. Index 0 her zaman ana monitördür.</summary>
public static class Monitors
{
    public static IReadOnlyList<MonitorInfo> GetAll()
    {
        var raw = new List<(Native.RECT b, Native.RECT w, bool p, string d)>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr hdc, ref Native.RECT r, IntPtr data) =>
        {
            var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (Native.GetMonitorInfo(h, ref mi))
                raw.Add((mi.rcMonitor, mi.rcWork, (mi.dwFlags & 1) != 0, mi.szDevice));
            return true;
        }, IntPtr.Zero);

        raw.Sort((a, b) => a.p != b.p ? (a.p ? -1 : 1) : a.b.Left != b.b.Left ? a.b.Left.CompareTo(b.b.Left) : a.b.Top.CompareTo(b.b.Top));

        var list = new List<MonitorInfo>(raw.Count);
        for (int i = 0; i < raw.Count; i++)
            list.Add(new MonitorInfo(i, raw[i].d, raw[i].b, raw[i].w, raw[i].p));
        return list;
    }

    public static MonitorInfo Get(int index)
    {
        var all = GetAll();
        if (all.Count == 0)
            throw new InvalidOperationException("Monitör bulunamadı");
        return index >= 0 && index < all.Count ? all[index] : all[0];
    }
}
