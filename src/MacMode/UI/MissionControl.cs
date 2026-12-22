using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>
/// Açık pencerelerin hepsi yerlerinden süzülerek yan yana dizilir. Görüntüler canlıdır ve ekran kartında
/// Windows'un pencere yöneticisi tarafından çizilir (DWM küçük resimleri); kopya alınmaz.
/// </summary>
internal sealed class MissionControl : FadeWindow
{
    private sealed class Item
    {
        public required AppWindow Window;
        public required IntPtr Thumb;
        /// <summary>Mac düğmelerinin örtüsü de pencereyle birlikte küçülür.</summary>
        public IntPtr Buttons, Overlay;
        public RECT ButtonsAt;
        public Box From, To, Now;
        public required Border Ring, Label;
    }

    private readonly MonitorInfo _monitor;
    private readonly List<Item> _items = [];
    private readonly Canvas _canvas = new();
    private readonly Border _dim = new() { Background = Theme.B(0xFF05060A), Opacity = 0 };
    private int _selected = -1;
    private bool _closing, _ready;
    private Action? _cancel;
    public Action? Cancelled { get; init; }

    public MissionControl(MonitorInfo m, Engine engine, IEnumerable<AppWindow> windows, Func<IntPtr, IntPtr> overlayOf) : base(activatable: true)
    {
        _monitor = m;
        Title = "Mission Control";
        var back = Wallpaper(m, engine);
        Content = new Grid { Background = back, Children = { _dim, _canvas } };
        Place(m.Bounds);
        foreach (var w in windows)
        {
            var r = Native.VisibleBounds(w.Hwnd);
            if (r.Width < 40 || r.Height < 30 || Native.DwmRegisterThumbnail(Hwnd, w.Hwnd, out var thumb) != 0) continue;
            var title = Ui.Text(w.Title, 12.5, Theme.White, FontWeights.SemiBold);
            var it = new Item
            {
                Window = w, Thumb = thumb, From = Local(r),
                Ring = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(4), BorderBrush = Theme.Accent, Visibility = Visibility.Hidden },
                Label = new Border { CornerRadius = new CornerRadius(7), Background = Theme.B(0x99000000), Padding = new Thickness(10, 3, 10, 4), Child = title, Opacity = 0 },
            };
            if (overlayOf(w.Hwnd) is var o && o != IntPtr.Zero && Native.GetWindowRect(o, out it.ButtonsAt) && Native.DwmRegisterThumbnail(Hwnd, o, out var bt) == 0) (it.Buttons, it.Overlay) = (bt, o);
            _items.Add(it);
            _canvas.Children.Add(it.Ring);
            _canvas.Children.Add(it.Label);
        }
        var to = Motion.Spread([.. _items.Select(i => i.From)], new Box(50, MenuBarWindow.BarHeight + 40, m.WidthDip - 100, m.HeightDip - MenuBarWindow.BarHeight - 110), 46);
        for (var i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            it.To = to[i];
            it.Label.MaxWidth = Math.Max(120, it.To.W);
            it.Label.Measure(new Size(it.Label.MaxWidth, 40));
            Canvas.SetLeft(it.Label, it.To.X + (it.To.W - it.Label.DesiredSize.Width) / 2);
            Canvas.SetTop(it.Label, it.To.Bottom + 10);
            (it.Ring.Width, it.Ring.Height) = (it.To.W + 14, it.To.H + 14);
            Canvas.SetLeft(it.Ring, it.To.X - 7);
            Canvas.SetTop(it.Ring, it.To.Y - 7);
        }
        if (_items.Count == 0)
        {
            var none = Ui.Text("Açık pencere yok", 22, Theme.B(0xCCFFFFFF), FontWeights.Medium);
            none.Width = m.WidthDip;
            none.TextAlignment = TextAlignment.Center;
            Canvas.SetTop(none, m.HeightDip * .45);
            _canvas.Children.Add(none);
        }
        Lay(0);
        MouseMove += (_, e) => Select(At(e.GetPosition(_canvas)));
        MouseLeftButtonUp += (_, e) => { var i = At(e.GetPosition(_canvas)); Dismiss(i < 0 ? null : _items[i].Window); };
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => { if (_ready) Dismiss(null, instant: true); };
    }

    private static Brush Wallpaper(MonitorInfo m, Engine engine)
    {
        ImageSource? img = null;
        if (engine.WallpaperImage is { } path)
            Log.Try("Mission Control arka planı", () =>
            {
                var b = new BitmapImage();
                using var fs = File.OpenRead(path);
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.DecodePixelWidth = Math.Min(1920, m.Bounds.Width);
                b.StreamSource = fs;
                b.EndInit();
                b.Freeze();
                img = b;
            });
        img ??= Glass.ScreenImage(m);
        return img == null ? Theme.B(0xFF2A3345) : new ImageBrush(img) { Stretch = Stretch.UniformToFill };
    }

    private Box Local(RECT r) => new((r.Left - _monitor.Bounds.Left) / _monitor.Scale, (r.Top - _monitor.Bounds.Top) / _monitor.Scale, r.Width / _monitor.Scale, r.Height / _monitor.Scale);

    private RECT Px(Box b) => new(_monitor.Px(b.X), _monitor.Px(b.Y), _monitor.Px(b.Right), _monitor.Px(b.Bottom));

    private static void Put(IntPtr thumb, RECT r)
    {
        var p = new Native.THUMBNAIL_PROPERTIES { dwFlags = 1 | 4 | 8 | 16 /* hedef, saydamlık, görünür, tüm pencere */, rcDestination = r, opacity = 255, fVisible = true };
        Native.DwmUpdateThumbnailProperties(thumb, ref p);
    }

    /// <param name="t">0 = pencereler gerçek yerinde, 1 = dizilmiş</param>
    private void Lay(double t)
    {
        double L(double a, double b) => a + (b - a) * t;
        // Kayıt sırası üstte çizim sırasıdır; en öndeki pencere en son kaydedilir (bkz. Engine)
        foreach (var i in _items)
        {
            i.Now = new Box(L(i.From.X, i.To.X), L(i.From.Y, i.To.Y), L(i.From.W, i.To.W), L(i.From.H, i.To.H));
            Put(i.Thumb, Px(i.Now));
            if (i.Buttons == IntPtr.Zero) continue;
            var b = Local(i.ButtonsAt);
            var k = i.Now.W / i.From.W;
            Put(i.Buttons, Px(new Box(i.Now.X + (b.X - i.From.X) * k, i.Now.Y + (b.Y - i.From.Y) * k, b.W * k, b.H * k)));
        }
        _dim.Opacity = .42 * t;
        foreach (var i in _items) i.Label.Opacity = Math.Max(0, t * 2 - 1);
    }

    private int At(Point p) => _items.FindLastIndex(i => p.X >= i.Now.X && p.X < i.Now.Right && p.Y >= i.Now.Y && p.Y < i.Now.Bottom);

    private void Select(int i)
    {
        if (!_ready || _closing || i == _selected) return;
        if (_selected >= 0) _items[_selected].Ring.Visibility = Visibility.Hidden;
        _selected = i;
        if (i >= 0) _items[i].Ring.Visibility = Visibility.Visible;
    }

    private void OnKey(object s, KeyEventArgs e)
    {
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape: Dismiss(null); break;
            case Key.Enter: Dismiss(_selected < 0 ? null : _items[_selected].Window); break;
            case Key.Right or Key.Down or Key.Tab: if (_items.Count > 0) Select((_selected + 1) % _items.Count); break;
            case Key.Left or Key.Up: if (_items.Count > 0) Select((Math.Max(_selected, 0) + _items.Count - 1) % _items.Count); break;
            default: e.Handled = false; break;
        }
    }

    public async void Open()
    {
        Show();
        Native.SetForegroundWindow(Hwnd);
        Activate();
        await FadeTo(1, 70); // ilk kare masaüstünün aynısıdır
        _cancel = Frames.Run(330, t => Lay(Frames.EaseOut(t)), () => _ready = true);
    }

    public async void Dismiss(AppWindow? go, bool instant = false)
    {
        if (_closing) return;
        _closing = true;
        _cancel?.Invoke();
        foreach (var i in _items) i.Ring.Visibility = Visibility.Hidden;
        if (go != null)
        {
            // Seçilen pencere öne gelir: küçük resmi de en üstte uçsun
            if (_items.Find(i => i.Window == go) is { } top) Raise(top);
            WindowTracker.Activate(go.Hwnd);
        }
        else if (IsActive) Cancelled?.Invoke();
        Topmost = true;
        if (!instant)
        {
            var end = new TaskCompletionSource();
            Frames.Run(270, t => Lay(1 - Frames.EaseInOut(t)), () => end.TrySetResult());
            await end.Task;
        }
        await FadeTo(0, 90);
        Close();
    }

    private void Raise(Item i)
    {
        Native.DwmUnregisterThumbnail(i.Thumb);
        if (Native.DwmRegisterThumbnail(Hwnd, i.Window.Hwnd, out var t) == 0) i.Thumb = t;
        if (i.Buttons != IntPtr.Zero)
        {
            Native.DwmUnregisterThumbnail(i.Buttons);
            if (Native.DwmRegisterThumbnail(Hwnd, i.Overlay, out i.Buttons) != 0) i.Buttons = IntPtr.Zero;
        }
        Lay(1);
    }

    protected override void OnClosed(EventArgs e)
    {
        _cancel?.Invoke();
        foreach (var i in _items) { Native.DwmUnregisterThumbnail(i.Thumb); if (i.Buttons != IntPtr.Zero) Native.DwmUnregisterThumbnail(i.Buttons); }
        base.OnClosed(e);
    }
}
