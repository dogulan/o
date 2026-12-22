using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MacMode.Core;
using MacMode.Interop;

namespace MacMode.UI;

/// <summary>
/// Cam efekti. Sürekli çalışan gerçek zamanlı bulanıklık yerine bir kez hesaplanmış küçük bir bulanık
/// görüntü kullanılır: sabit çubuklar duvar kağıdını, açılır paneller açıldıkları andaki ekranı gösterir.
/// Sonuç boştayken GPU/CPU kullanmaz ve Windows'ta saydamlık kapalıyken bile aynı görünür.
/// </summary>
internal static class Glass
{
    private const int Width = 480;
    private static readonly Dictionary<string, BitmapSource> Screens = [];
    private static BitmapSource? _wallpaper;

    /// <summary>Küçültülmüş duvar kağıdı ("Bu Mac Hakkında" çizimi için).</summary>
    public static BitmapSource? Wallpaper => _wallpaper;

    public static void LoadWallpaper(string? path)
    {
        Screens.Clear();
        _wallpaper = null;
        if (path == null || !File.Exists(path)) return;
        Log.Try("Cam: duvar kağıdı", () =>
        {
            using var fs = File.OpenRead(path); // uzantısız TranscodedWallpaper da açılabilsin
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = Width * 2;
            b.StreamSource = fs;
            b.EndInit();
            b.Freeze();
            _wallpaper = b;
        });
    }

    /// <summary>Ekranın verilen bölgesinin arkasına düşen bulanık duvar kağıdı.</summary>
    public static Brush ForRegion(MonitorInfo m, RECT r)
    {
        if (ScreenImage(m) is not { } img) return Theme.B(0xFF3A4A63);
        var brush = new ImageBrush(img)
        {
            Stretch = Stretch.Fill,
            ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
            Viewbox = new Rect((r.Left - m.Bounds.Left) / (double)m.Bounds.Width, (r.Top - m.Bounds.Top) / (double)m.Bounds.Height,
                r.Width / (double)m.Bounds.Width, r.Height / (double)m.Bounds.Height),
        };
        brush.Freeze();
        return brush;
    }

    public static ImageSource? ScreenImage(MonitorInfo m)
    {
        if (Screens.TryGetValue(m.Device, out var s)) return s;
        if (_wallpaper is not { } w) return null;
        // "Doldur" yerleşimi: en-boy oranına göre ortadan kırp
        double target = (double)m.Bounds.Width / m.Bounds.Height, have = (double)w.PixelWidth / w.PixelHeight;
        int cw = have > target ? (int)(w.PixelHeight * target) : w.PixelWidth, ch = have > target ? w.PixelHeight : (int)(w.PixelWidth / target);
        var crop = new CroppedBitmap(w, new Int32Rect((w.PixelWidth - cw) / 2, (w.PixelHeight - ch) / 2, Math.Max(1, cw), Math.Max(1, ch)));
        var px = Pixels(new TransformedBitmap(crop, new ScaleTransform((double)Width / cw, (double)Width / cw)), out var ow, out var oh);
        return Screens[m.Device] = Blur(px, ow, oh, 6, 1.35);
    }

    /// <summary>Bölgenin ortalama parlaklığı (0-1); çubuk yazısının siyah mı beyaz mı olacağını belirler.</summary>
    public static double Luminance(MonitorInfo m, RECT r)
    {
        if (ScreenImage(m) is not BitmapSource img) return 0.3;
        double k = (double)img.PixelWidth / m.Bounds.Width;
        var rect = new Int32Rect((int)((r.Left - m.Bounds.Left) * k), (int)((r.Top - m.Bounds.Top) * k), Math.Max(1, (int)(r.Width * k)), Math.Max(1, (int)(r.Height * k)));
        rect.Width = Math.Min(rect.Width, img.PixelWidth - rect.X);
        rect.Height = Math.Min(rect.Height, img.PixelHeight - rect.Y);
        if (rect.Width <= 0 || rect.Height <= 0) return 0.3;
        var p = new byte[rect.Width * rect.Height * 4];
        img.CopyPixels(rect, p, rect.Width * 4, 0);
        double sum = 0;
        for (var i = 0; i < p.Length; i += 4) sum += .114 * p[i] + .587 * p[i + 1] + .299 * p[i + 2];
        return sum / (p.Length / 4) / 255;
    }

    /// <summary>Ekranın o anki görüntüsünü küçültüp bulanıklaştırır (yalnızca panel açılırken, birkaç ms).</summary>
    public static ImageSource? Capture(RECT r)
    {
        int w = Math.Max(1, r.Width / 4), h = Math.Max(1, r.Height / 4);
        var screen = Native.GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return null;
        var dc = Native.CreateCompatibleDC(screen);
        IntPtr bmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            bmp = Native.CreateDIBSection(dc, ref bi, 0, out var bits, IntPtr.Zero, 0);
            if (bmp == IntPtr.Zero) return null;
            old = Native.SelectObject(dc, bmp);
            _ = Native.SetStretchBltMode(dc, 4); // HALFTONE
            if (!Native.StretchBlt(dc, 0, 0, w, h, screen, r.Left, r.Top, r.Width, r.Height, 0x00CC0020)) return null;
            var px = new byte[w * h * 4];
            Marshal.Copy(bits, px, 0, px.Length);
            return Blur(px, w, h, 7, 1.4);
        }
        finally
        {
            if (old != IntPtr.Zero) Native.SelectObject(dc, old);
            if (bmp != IntPtr.Zero) Native.DeleteObject(bmp);
            Native.DeleteDC(dc);
            _ = Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    public static byte[] Pixels(BitmapSource s, out int w, out int h)
    {
        if (s.Format != PixelFormats.Bgr32 && s.Format != PixelFormats.Bgra32) s = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
        (w, h) = (s.PixelWidth, s.PixelHeight);
        var p = new byte[w * h * 4];
        s.CopyPixels(p, w * 4, 0);
        return p;
    }

    /// <summary>Üç geçişli kutu bulanıklığı (Gauss'a yakın) + doygunluk artışı (macOS "vibrancy").</summary>
    private static BitmapSource Blur(byte[] p, int w, int h, int radius, double saturation)
    {
        var tmp = new byte[p.Length];
        for (var i = 0; i < 3; i++)
        {
            Box(p, tmp, w, h, 4, w * 4, radius);
            Box(tmp, p, h, w, w * 4, 4, radius);
        }
        for (var i = 0; i < p.Length; i += 4)
        {
            var l = .114 * p[i] + .587 * p[i + 1] + .299 * p[i + 2];
            for (var c = 0; c < 3; c++) p[i + c] = (byte)Math.Clamp(l + (p[i + c] - l) * saturation, 0, 255);
            p[i + 3] = 255;
        }
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, p, w * 4);
        b.Freeze();
        return b;
    }

    /// <summary>Tek eksenli kayan pencere: maliyet yarıçaptan bağımsız.</summary>
    private static void Box(byte[] src, byte[] dst, int n, int lines, int step, int stride, int r)
    {
        var size = 2 * r + 1;
        for (var line = 0; line < lines; line++)
            for (var c = 0; c < 3; c++)
            {
                var o = line * stride + c;
                var sum = src[o] * (r + 1);
                for (var i = 1; i <= r; i++) sum += src[o + Math.Min(i, n - 1) * step];
                for (var i = 0; i < n; i++)
                {
                    dst[o + i * step] = (byte)(sum / size);
                    sum += src[o + Math.Min(i + r + 1, n - 1) * step] - src[o + Math.Max(i - r, 0) * step];
                }
            }
    }
}
