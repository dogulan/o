using System.Runtime.InteropServices;

namespace MacMode.Interop;

/// <summary>GDI ile ekran ve pencere görüntüsü (BGRA, yukarıdan aşağı).</summary>
internal static class ScreenGrab
{
    /// <summary>Ekranın bir bölgesini w×h piksele küçülterek (ya da birebir) okur.</summary>
    public static byte[]? Screen(RECT r, int w, int h)
    {
        var screen = Native.GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return null;
        try
        {
            return Render(w, h, dc =>
            {
                if (w == r.Width && h == r.Height) return Native.BitBlt(dc, 0, 0, w, h, screen, r.Left, r.Top, 0x00CC0020);
                _ = Native.SetStretchBltMode(dc, 4); // HALFTONE
                return Native.StretchBlt(dc, 0, 0, w, h, screen, r.Left, r.Top, r.Width, r.Height, 0x00CC0020);
            });
        }
        finally { _ = Native.ReleaseDC(IntPtr.Zero, screen); }
    }

    public static byte[]? Screen(RECT r) => Screen(r, r.Width, r.Height);

    /// <summary>Pencerenin kendi içeriği (üstünde başka pencere olsa bile).</summary>
    public static byte[]? Window(IntPtr hwnd, int w, int h) => Render(w, h, dc => Native.PrintWindow(hwnd, dc, 2 /* PW_RENDERFULLCONTENT */));

    private static byte[]? Render(int w, int h, Func<IntPtr, bool> draw)
    {
        if (w <= 0 || h <= 0) return null;
        var dc = Native.CreateCompatibleDC(IntPtr.Zero);
        IntPtr bmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            bmp = Native.CreateDIBSection(dc, ref bi, 0, out var bits, IntPtr.Zero, 0);
            if (bmp == IntPtr.Zero) return null;
            old = Native.SelectObject(dc, bmp);
            if (!draw(dc)) return null;
            var px = new byte[w * h * 4];
            Marshal.Copy(bits, px, 0, px.Length);
            return px;
        }
        finally
        {
            if (old != IntPtr.Zero) Native.SelectObject(dc, old);
            if (bmp != IntPtr.Zero) Native.DeleteObject(bmp);
            Native.DeleteDC(dc);
        }
    }

    /// <summary>Önceden çarpılmış BGRA görüntüyü piksel saydamlıklı pencereye basar; konum ve boyut aynı anda değişir.</summary>
    public static void UpdateLayered(IntPtr hwnd, int x, int y, int w, int h, byte[] pbgra)
    {
        var dc = Native.CreateCompatibleDC(IntPtr.Zero);
        var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        var bmp = Native.CreateDIBSection(dc, ref bi, 0, out var bits, IntPtr.Zero, 0);
        if (bmp == IntPtr.Zero) { Native.DeleteDC(dc); return; }
        Marshal.Copy(pbgra, 0, bits, Math.Min(pbgra.Length, w * h * 4));
        var old = Native.SelectObject(dc, bmp);
        var (pos, size, zero, blend) = (new POINT { X = x, Y = y }, new SIZE { cx = w, cy = h }, new POINT(), 0x01FF0000u); // AC_SRC_ALPHA, 255
        Native.UpdateLayeredWindow(hwnd, IntPtr.Zero, ref pos, ref size, dc, ref zero, 0, ref blend, 2);
        Native.SelectObject(dc, old);
        Native.DeleteObject(bmp);
        Native.DeleteDC(dc);
    }
}
