using System.Runtime.InteropServices;
using MacMode.Interop;

namespace MacMode.Sys;

internal enum Tile { Left, Right, Top, Bottom, Fill, Center }

/// <summary>Pencereyi çalışma alanının (menü çubuğu ve Dock dışında kalan yer) bir bölümüne yerleştirir.</summary>
internal static class Tiling
{
    public static void Apply(IntPtr h, Tile t)
    {
        if (Monitors.Get(Native.MonitorFromWindow(h, 2)) is not { } m) return;
        if (Native.IsZoomed(h)) Native.ShowWindow(h, Native.SW_RESTORE);
        var gap = m.Px(6);
        var a = new RECT(m.Work.Left + gap, m.Work.Top + gap, m.Work.Right - gap, m.Work.Bottom - gap);
        int mx = (a.Left + a.Right) / 2, my = (a.Top + a.Bottom) / 2, half = gap / 2;
        var v = Native.VisibleBounds(h);
        var r = t switch
        {
            Tile.Left => new RECT(a.Left, a.Top, mx - half, a.Bottom),
            Tile.Right => new RECT(mx + half, a.Top, a.Right, a.Bottom),
            Tile.Top => new RECT(a.Left, a.Top, a.Right, my - half),
            Tile.Bottom => new RECT(a.Left, my + half, a.Right, a.Bottom),
            Tile.Fill => a,
            _ => new RECT(mx - v.Width / 2, my - v.Height / 2, mx + v.Width - v.Width / 2, my + v.Height - v.Height / 2),
        };
        // Pencere dikdörtgeni, görünmeyen boyutlandırma payını da içerir
        Native.GetWindowRect(h, out var o);
        Native.SetWindowPos(h, IntPtr.Zero, r.Left - (v.Left - o.Left), r.Top - (v.Top - o.Top), r.Width + (v.Left - o.Left) + (o.Right - v.Right), r.Height + (v.Top - o.Top) + (o.Bottom - v.Bottom),
            Native.SWP_NOZORDER | Native.SWP_ASYNC);
        WindowTracker.Activate(h);
    }
}
