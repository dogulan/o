using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>
/// Pencerenin Dock ikonuna "cin gibi" süzülmesi ve geri açılması.
/// Ekranın o bölgesi önceki görüntüsüyle örtülür, pencere altında gerçekten küçültülür/açılır, sonra iki görüntü
/// arasındaki geçiş ekran kartında çizilir. Bir adım başarısız olursa Windows'un kendi geçişi kullanılır.
/// </summary>
internal sealed class MotionWindow : FadeWindow
{
    private const int Rows = 56;
    private static bool _busy;
    private static MotionWindow? _open;
    private readonly RECT _region;
    private readonly double _scale;
    private readonly Image _back = new() { Stretch = Stretch.Fill };
    private readonly MeshGeometry3D _mesh = new();
    private readonly ImageBrush _skin = new() { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1, 1), Stretch = Stretch.Fill };
    private readonly Viewport3D _view;

    private MotionWindow(MonitorInfo m, RECT region, byte[] first) : base(activatable: false)
    {
        (_region, _scale) = (region, m.Scale);
        double w = region.Width / _scale, h = region.Height / _scale;
        _back.Source = Bitmap(first, region.Width, region.Height);
        RenderOptions.SetBitmapScalingMode(_back, BitmapScalingMode.NearestNeighbor);
        for (var i = 0; i <= Rows; i++)
        {
            _mesh.TextureCoordinates.Add(new Point(0, i / (double)Rows));
            _mesh.TextureCoordinates.Add(new Point(1, i / (double)Rows));
            if (i == Rows) break;
            var n = i * 2;
            foreach (var k in new[] { n, n + 2, n + 1, n + 1, n + 2, n + 3 }) _mesh.TriangleIndices.Add(k);
        }
        _view = new Viewport3D
        {
            Visibility = Visibility.Hidden, ClipToBounds = false,
            Camera = new OrthographicCamera(new Point3D(w / 2, -h / 2, 10), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), w),
            Children = { new ModelVisual3D { Content = new Model3DGroup { Children = { new AmbientLight(Colors.White), new GeometryModel3D(_mesh, new DiffuseMaterial(_skin)) } } } },
        };
        Content = new Grid { Children = { _back, _view } };
        Place(region);
    }

    private static BitmapSource Bitmap(byte[] px, int w, int h)
    {
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        b.Freeze();
        return b;
    }

    /// <summary>Bölge görüntüsünden pencereyi keser; köşeler Windows 11'deki gibi yuvarlatılır.</summary>
    private void SetSkin(byte[] region, RECT window, bool rounded)
    {
        int w = window.Width, h = window.Height;
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++) Buffer.BlockCopy(region, ((window.Top - _region.Top + y) * _region.Width + window.Left - _region.Left) * 4, px, y * w * 4, w * 4);
        for (var i = 3; i < px.Length; i += 4) px[i] = 255;
        var r = rounded ? (int)(8 * _scale) : 0;
        for (var y = 0; y < r; y++)
            for (var x = 0; x < r; x++)
            {
                double dx = r - x - .5, dy = r - y - .5;
                if (dx * dx + dy * dy <= r * r) continue;
                foreach (var (cx, cy) in new[] { (x, y), (w - 1 - x, y), (x, h - 1 - y), (w - 1 - x, h - 1 - y) }) px[(cy * w + cx) * 4 + 3] = 0;
            }
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        b.Freeze();
        _skin.ImageSource = b;
    }

    private void Shape(double p, Box window, Box icon, bool genie)
    {
        var pts = new Point3DCollection((Rows + 1) * 2);
        for (var i = 0; i <= Rows; i++)
        {
            var (l, r, y) = genie ? Motion.Genie(p, i / (double)Rows, window, icon) : Motion.Scale(p, i / (double)Rows, window, icon);
            pts.Add(new Point3D(l, -y, 0));
            pts.Add(new Point3D(r, -y, 0));
        }
        _mesh.Positions = pts;
    }

    private Box Local(RECT r) => new((r.Left - _region.Left) / _scale, (r.Top - _region.Top) / _scale, r.Width / _scale, r.Height / _scale);

    private static Task NextFrame()
    {
        var t = new TaskCompletionSource();
        void H(object? s, EventArgs e) { CompositionTarget.Rendering -= H; t.TrySetResult(); }
        CompositionTarget.Rendering += H;
        return t.Task;
    }

    private static RECT Union(RECT a, RECT b, RECT clip) => new(Math.Max(clip.Left, Math.Min(a.Left, b.Left)), Math.Max(clip.Top, Math.Min(a.Top, b.Top)),
        Math.Min(clip.Right, Math.Max(a.Right, b.Right)), Math.Min(clip.Bottom, Math.Max(a.Bottom, b.Bottom)));

    private static RECT Cut(RECT r, RECT c) => new(Math.Max(r.Left, c.Left), Math.Max(r.Top, c.Top), Math.Min(r.Right, c.Right), Math.Min(r.Bottom, c.Bottom));

    /// <param name="icon">Dock ikonunun ekrandaki yeri</param>
    /// <param name="hidden">Pencere küçültüldükten sonra, yeni görüntü alınmadan önce çağrılır</param>
    public static async void Minimize(IntPtr h, RECT icon, MonitorInfo m, bool genie, Action hidden)
    {
        var window = Cut(Native.VisibleBounds(h), m.Bounds);
        if (_busy || window.Width < 60 || window.Height < 40) { WindowTracker.Minimize(h); return; }
        var done = false;
        await Play(m, Union(window, icon, m.Bounds), h, async (w, before) =>
        {
            w.SetSkin(before, window, !Native.IsZoomed(h));
            WindowTracker.Minimize(h);
            done = true;
            for (var i = 0; i < 40 && !Native.IsIconic(h); i++) await Task.Delay(10);
            if (!Native.IsIconic(h)) return null; // uygulama küçülmeyi reddetti
            hidden();
            await Task.Delay(34);
            return ScreenGrab.Screen(w._region) is { } after ? (after, null, window, false) : null;
        }, icon, genie, 460);
        if (!done) WindowTracker.Minimize(h);
    }

    public static async void Restore(IntPtr h, RECT icon, MonitorInfo m, bool genie)
    {
        var wp = new Native.WINDOWPLACEMENT { length = 44 };
        if (_busy || !Native.GetWindowPlacement(h, ref wp)) { WindowTracker.Activate(h); return; }
        var maximized = (wp.flags & 2) != 0; // WPF_RESTORETOMAXIMIZED
        // Kayıtlı konum çalışma alanına göredir
        int ox = m.Work.Left - m.Bounds.Left, oy = m.Work.Top - m.Bounds.Top;
        var guess = maximized ? m.Work : Cut(new RECT(wp.normal.Left + ox, wp.normal.Top + oy, wp.normal.Right + ox, wp.normal.Bottom + oy), m.Bounds);
        if (guess.Width < 60 || guess.Height < 40) { WindowTracker.Activate(h); return; } // başka ekranda
        var done = false;
        await Play(m, Union(guess, icon, m.Bounds), h, async (w, before) =>
        {
            WindowTracker.Activate(h);
            done = true;
            for (var i = 0; i < 40 && Native.IsIconic(h); i++) await Task.Delay(10);
            await Task.Delay(130); // uygulama içeriğini çizsin
            var r = Cut(Native.VisibleBounds(h), w._region);
            if (Native.IsIconic(h) || r.Width < 60 || r.Height < 40 || ScreenGrab.Screen(w._region) is not { } after) return null;
            w.SetSkin(after, r, !Native.IsZoomed(h));
            return (before, after, r, true);
        }, icon, genie, 420);
        if (!done) WindowTracker.Activate(h);
    }

    private static async Task Play(MonitorInfo m, RECT region, IntPtr target, Func<MotionWindow, byte[], Task<(byte[] Back, byte[]? End, RECT Window, bool Reverse)?>> act, RECT icon, bool genie, int ms)
    {
        _busy = true;
        MotionWindow? w = null;
        try
        {
            if (ScreenGrab.Screen(region) is not { } before) return;
            w = _open = new MotionWindow(m, region, before);
            // Örtü, altındaki ekranın yakalanmasını engellemesin (Windows 10 2004+)
            if (!Native.SetWindowDisplayAffinity(w.Hwnd, 0x11)) return;
            w.Show();
            await NextFrame();
            await NextFrame();
            await NextFrame();
            w.Alpha = 1;
            await Task.Delay(20);
            Transitions(target, off: true);
            (byte[] Back, byte[]? End, RECT Window, bool Reverse)? r;
            try { r = await act(w, before); }
            finally { Transitions(target, off: false); }
            if (r is not { } a) return;
            Box from = w.Local(a.Window), to = w.Local(icon);
            w.Shape(a.Reverse ? 1 : 0, from, to, genie);
            w._back.Source = Bitmap(a.Back, region.Width, region.Height);
            w._view.Visibility = Visibility.Visible;
            var end = new TaskCompletionSource();
            Frames.Run(ms, t => w.Shape(a.Reverse ? 1 - t : t, from, to, genie), () => end.TrySetResult());
            await end.Task;
            if (a.End != null) { w._back.Source = Bitmap(a.End, region.Width, region.Height); w._view.Visibility = Visibility.Hidden; }
            await NextFrame();
            await NextFrame();
        }
        catch (Exception e) { Log.Error("Pencere geçişi", e); }
        finally
        {
            w?.Close();
            _open = null;
            _busy = false;
            Engine.Current.TrimSoon();
        }
    }

    /// <summary>Windows'un kendi küçültme animasyonu, örtünün altında ikinci kez oynamasın.</summary>
    private static void Transitions(IntPtr h, bool off) { var v = off ? 1 : 0; Native.DwmSetWindowAttribute(h, 3 /* DWMWA_TRANSITIONS_FORCEDISABLED */, ref v, 4); }

    /// <summary>Çıkışta yarım kalan geçişi ekrandan kaldırır.</summary>
    public static void Shutdown() { _busy = true; _open?.Close(); }
}
