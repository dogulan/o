using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>Yüzen cam Dock. Büyütme <see cref="DockMath"/> ile hesaplanır; boştayken hiç çizim yapılmaz.</summary>
internal sealed class DockWindow : ShellWindow
{
    private const double Gap = 7, PadX = 7, PadTop = 6, PadBottom = 9, Bottom = 5, LabelRoom = 40;

    private sealed class Tile
    {
        public required DockItem Item;
        public required FrameworkElement Visual;
        public required Image? Icon;
        public required Ellipse Dot;
        public required TranslateTransform Bounce;
        public double Base;
        public DateTime BounceUntil, Asked;
        public bool Bouncing;
        /// <summary>0 = yok, 1 = tam boy; ikon Dock'a girerken büyür, çıkarken küçülür.</summary>
        public double Grow = 1;
        public bool Leaving;
    }

    private readonly MonitorInfo _monitor;
    private readonly Engine _engine;
    public string Device => _monitor.Device;
    private readonly DockModel _model;
    private readonly Canvas _canvas = new();
    private readonly Grid _panel = new() { IsHitTestVisible = true };
    private readonly Border _panelGlass = new(), _label;
    private readonly TextBlock _labelText;
    private readonly TranslateTransform _slide = new();
    private readonly List<Tile> _tiles = [];
    private double[] _widths = [], _lefts = [], _sizes = [];

    private double _icon, _windowWidth, _windowHeight, _origin, _baseWidth;
    private double _mouse, _k, _kTarget, _hide, _hideTarget;
    private bool _ticking, _dirty;
    private TimeSpan _lastTick;
    private Tile? _hover;
    private RECT _glassRect;

    // Sürükleme
    private Tile? _pressed;
    private Point _pressPoint;
    private bool _dragging;

    /// <summary>Alt kenarda ayrılacak yükseklik (DIP).</summary>
    public static double ReservedHeight(Settings s) => s.DockIconSize + PadTop + PadBottom + Bottom + 4;

    public DockWindow(MonitorInfo m, Engine engine, DockModel model) : base(activatable: false, perPixelAlpha: true)
    {
        (_monitor, _engine, _model) = (m, engine, model);
        var r = new CornerRadius(22);
        _panelGlass.CornerRadius = r;
        _panel.Children.Add(new Border { CornerRadius = r, Background = Theme.B(0x01000000), Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = .3 } });
        _panel.Children.Add(_panelGlass);
        _panel.Children.Add(new Border { CornerRadius = r, Background = Theme.DockTint, BorderBrush = Theme.B(0x24000000), BorderThickness = new Thickness(.6) });
        _panel.Children.Add(new Border { CornerRadius = new CornerRadius(21.4), Margin = new Thickness(.6), BorderBrush = Theme.Specular, BorderThickness = new Thickness(1.1) });

        _labelText = Ui.Text("", 13, Theme.Text, FontWeights.Medium);
        _label = new Border
        {
            Child = _labelText, Padding = new Thickness(12, 5, 12, 6), CornerRadius = new CornerRadius(14), Background = Theme.PanelSolid, BorderBrush = Theme.Hairline, BorderThickness = new Thickness(.8),
            Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Direction = 270, Opacity = .3 }, Visibility = Visibility.Collapsed, IsHitTestVisible = false,
        };
        _canvas.RenderTransform = _slide;
        _canvas.Children.Add(_panel);
        Panel.SetZIndex(_label, 10);
        _canvas.Children.Add(_label);
        var root = new Grid { Children = { _canvas } };
        if (engine.Settings.DockAutoHide)
        {
            // Alt kenarda gözle görünmeyen tetikleme şeridi
            var strip = new Border { Height = 3, Background = Theme.B(0x01000000), VerticalAlignment = VerticalAlignment.Bottom };
            strip.MouseEnter += (_, _) => { _hideTarget = 0; Wake(); };
            root.Children.Add(strip);
            _hide = _hideTarget = 1;
        }
        Content = root;

        MouseMove += OnMove;
        MouseLeave += (_, _) => { if (_dragging) return; _kTarget = 0; Hover(null); if (engine.Settings.DockAutoHide && Popover.Current == null) _hideTarget = 1; Wake(); };
        // Açılışta ve oyundan dönüşte aşağıdan yükselerek gelir
        IsVisibleChanged += (_, _) => { if (IsVisible && !engine.Settings.DockAutoHide) { _hide = 1; _hideTarget = 0; Arrange(); Wake(); } };
        AllowDrop = true;
        DragOver += OnDragOver;
        Drop += OnDrop;
        Rebuild();
    }

    // ---- İçerik ----

    public void Rebuild()
    {
        var items = _model.Items;
        // Ekrana sığmıyorsa küçült
        var n = items.Count(i => i.Kind != DockKind.Separator);
        var mag = _engine.Settings.DockMagnification;
        var icon = _engine.Settings.DockIconSize;
        icon = Math.Max(20, Math.Min(icon, (_monitor.WidthDip - 60 - 2 * PadX) / Math.Max(1, n + (mag - 1) * 2.6) - Gap));

        var before = _tiles.ToList();
        var old = _tiles.ToDictionary(t => t.Item.Key);
        var sizeChanged = Math.Abs(icon - _icon) > .01;
        _icon = icon;
        _tiles.Clear();
        foreach (var i in items)
        {
            if (old.Remove(i.Key, out var t)) t.Item = i;
            else { t = Create(i); t.Grow = before.Count == 0 ? 1 : 0; _canvas.Children.Add(t.Visual); }
            t.Leaving = false;
            t.Base = i.Kind == DockKind.Separator ? 13 : _icon + Gap;
            t.Dot.Visibility = i.Running ? Visibility.Visible : Visibility.Collapsed;
            if (i.Running && t.Bouncing) t.BounceUntil = DateTime.MinValue; // pencere geldi: zıplamayı bitir
            _tiles.Add(t);
        }
        // Çıkan ikon, küçülüp kaybolana dek eski komşusunun yanında kalır
        foreach (var t in before.Where(t => old.ContainsKey(t.Item.Key)))
        {
            t.Leaving = true;
            var at = before.IndexOf(t);
            _tiles.Insert(at == 0 ? 0 : _tiles.IndexOf(before[at - 1]) + 1, t);
        }
        if (_hover is { } h && (h.Leaving || !_tiles.Contains(h))) Hover(null);
        Resize(sizeChanged);
        Wake();
    }

    private void Resize(bool force)
    {
        _widths = new double[_tiles.Count];
        (_lefts, _sizes) = (new double[_widths.Length], new double[_widths.Length]);
        var full = _tiles.Sum(t => t.Base);
        var mag = _engine.Settings.DockMagnification;
        var overflow = DockMath.MaxOverflow(mag, Radius);
        var width = Math.Min(_monitor.WidthDip, full + 2 * (PadX + overflow + 22));
        var height = Bottom + PadBottom + PadTop + _icon * mag + LabelRoom;
        if (force || Math.Abs(width - _windowWidth) > .5)
        {
            (_windowWidth, _windowHeight) = (width, height);
            int w = _monitor.Px(width), h = _monitor.Px(height), x = _monitor.Bounds.Left + (_monitor.Bounds.Width - w) / 2;
            Place(new RECT(x, _monitor.Bounds.Bottom - h, x + w, _monitor.Bounds.Bottom));
        }
        Arrange();
    }

    private double Radius => (_icon + Gap) * 2.6;

    private Tile Create(DockItem item)
    {
        var bounce = new TranslateTransform();
        var dot = new Ellipse { Width = 4, Height = 4, Fill = Theme.Dark ? Theme.B(0xD9FFFFFF) : Theme.B(0xB3000000), IsHitTestVisible = false };
        FrameworkElement visual;
        Image? img = null;
        if (item.Kind == DockKind.Separator)
            visual = new Canvas { Children = { new Rectangle { Width = 1, Fill = Theme.Dark ? Theme.B(0x55FFFFFF) : Theme.B(0x40000000) } }, IsHitTestVisible = false };
        else
        {
            img = new Image { Stretch = Stretch.Uniform, RenderTransform = bounce };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            // Arka plan saydam değil "Transparent": ikonun boş köşeleri de tıklanabilir
            visual = new HitCanvas { Background = Brushes.Transparent, Children = { img, dot } };
            System.Windows.Automation.AutomationProperties.SetName(visual, item.Name);
        }
        var t = new Tile { Item = item, Visual = visual, Icon = img, Dot = dot, Bounce = bounce };
        if (img != null)
        {
            SetIcon(t);
            visual.MouseLeftButtonDown += (_, e) => Press(t, e);
            visual.MouseLeftButtonUp += (_, e) => Release(t, e);
            visual.MouseRightButtonUp += (_, e) => { e.Handled = true; ShowMenu(t); };
        }
        return t;
    }

    private void SetIcon(Tile t) => IconService.Dock(t.Item, i => t.Icon!.Source = i, _engine.Trash.Full);

    /// <summary>Çöp doldu/boşaldı ya da gün değişti (Takvim ikonu).</summary>
    public void RefreshDynamicIcons()
    {
        foreach (var t in _tiles.Where(t => t.Item.Kind == DockKind.Trash || t.Item.Entry is { } e && IconService.ArtFor(e.Aumid, e.Exe) == "calendar")) SetIcon(t);
    }

    // ---- Yerleşim ----

    private void Arrange()
    {
        for (var i = 0; i < _tiles.Count; i++) _widths[i] = _tiles[i].Base * Frames.EaseInOut(_tiles[i].Grow);
        _baseWidth = _widths.Sum();
        _origin = (_windowWidth - _baseWidth) / 2;
        DockMath.Layout(_widths, _mouse - _origin, _engine.Settings.DockMagnification, Radius, Frames.EaseInOut(_k), _lefts, _sizes);
        var baseline = _windowHeight - Bottom - PadBottom;
        for (var i = 0; i < _tiles.Count; i++)
        {
            var t = _tiles[i];
            var x = _origin + _lefts[i];
            if (t.Icon == null)
            {
                var line = (Rectangle)((Canvas)t.Visual).Children[0];
                line.Height = _icon * .82;
                Canvas.SetLeft(line, _sizes[i] / 2);
                Canvas.SetLeft(t.Visual, x);
                Canvas.SetTop(t.Visual, baseline - _icon * .91);
                continue;
            }
            var size = _sizes[i] * _icon / (_icon + Gap);
            t.Icon.Width = t.Icon.Height = size;
            t.Dot.Opacity = t.Grow;
            var c = (Canvas)t.Visual;
            c.Width = _sizes[i];
            c.Height = size + PadBottom;
            Canvas.SetLeft(t.Icon, (_sizes[i] - size) / 2);
            Canvas.SetLeft(t.Dot, (_sizes[i] - 4) / 2);
            Canvas.SetTop(t.Dot, size + 2.4);
            Canvas.SetLeft(c, x);
            Canvas.SetTop(c, baseline - size);
        }
        if (_tiles.Count == 0) return;
        double left = _origin + _lefts[0] - PadX, right = _origin + _lefts[^1] + _sizes[^1] + PadX, h = _icon + PadTop + PadBottom;
        (_panel.Width, _panel.Height) = (right - left, h);
        Canvas.SetLeft(_panel, left);
        Canvas.SetTop(_panel, _windowHeight - Bottom - h);
        _slide.Y = Frames.EaseInOut(_hide) * (h + Bottom + 8);

        // Cam, panelin ekrandaki gerçek yerinin arkasını gösterir
        int wx = _monitor.Bounds.Left + (_monitor.Bounds.Width - _monitor.Px(_windowWidth)) / 2;
        var rect = new RECT(wx + _monitor.Px(left), _monitor.Bounds.Bottom - _monitor.Px(Bottom + h), wx + _monitor.Px(right), _monitor.Bounds.Bottom - _monitor.Px(Bottom));
        if (!rect.SameAs(_glassRect)) { _glassRect = rect; _panelGlass.Background = Glass.ForRegion(_monitor, rect); }
        if (_hover != null) PlaceLabel();
    }

    private void Wake()
    {
        _dirty = true;
        if (_ticking) return;
        _ticking = true;
        _lastTick = TimeSpan.Zero;
        CompositionTarget.Rendering += Tick;
    }

    private void Tick(object? s, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastTick) return; // WPF aynı kare için iki kez çağırabilir
        var dt = _lastTick == TimeSpan.Zero ? .016 : Math.Min(.05, (now - _lastTick).TotalSeconds);
        _lastTick = now;
        double Approach(double v, double target, double sec) => v < target ? Math.Min(target, v + dt / sec) : Math.Max(target, v - dt / sec);
        double k = Approach(_k, _kTarget, .13), hide = Approach(_hide, _hideTarget, .22);
        var growing = false;
        foreach (var t in _tiles)
        {
            var g = Approach(t.Grow, t.Leaving ? 0 : 1, .26);
            growing |= g != t.Grow;
            t.Grow = g;
        }
        if (_tiles.Any(t => t.Leaving && t.Grow <= 0))
        {
            foreach (var t in _tiles.Where(t => t.Leaving && t.Grow <= 0)) _canvas.Children.Remove(t.Visual);
            _tiles.RemoveAll(t => t.Leaving && t.Grow <= 0);
            Resize(false);
        }
        if (k == _k && hide == _hide && !growing && !_dirty)
        {
            CompositionTarget.Rendering -= Tick;
            _ticking = false;
            return;
        }
        (_k, _hide, _dirty) = (k, hide, false);
        Arrange();
    }

    // ---- Fare ----

    private void OnMove(object s, MouseEventArgs e)
    {
        var p = e.GetPosition(_canvas);
        if (_pressed != null && e.LeftButton == MouseButtonState.Pressed && (_dragging || (p - _pressPoint).Length > 7)) { Drag(p); return; }
        if (Popover.Current != null) return;
        _mouse = Math.Clamp(p.X, _origin, _origin + _baseWidth);
        _kTarget = 1;
        _hideTarget = 0;
        Hover(_tiles.FirstOrDefault(t => t.Icon != null && t.Visual.IsMouseOver));
        Wake();
    }

    private void Hover(Tile? t)
    {
        if (_hover == t) return;
        _hover = t;
        _label.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
        if (t == null) return;
        _labelText.Text = t.Item.Name;
        _label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        PlaceLabel();
    }

    private void PlaceLabel()
    {
        var c = (Canvas)_hover!.Visual;
        Canvas.SetLeft(_label, Math.Clamp(Canvas.GetLeft(c) + c.Width / 2 - _label.DesiredSize.Width / 2, 2, Math.Max(2, _windowWidth - _label.DesiredSize.Width - 2)));
        Canvas.SetTop(_label, Math.Max(0, Canvas.GetTop(c) - _label.DesiredSize.Height - 6));
    }

    private void Press(Tile t, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _pressed = t;
        _pressPoint = e.GetPosition(_canvas);
        t.Icon!.Opacity = .72;
        t.Visual.CaptureMouse();
    }

    private void Release(Tile t, MouseButtonEventArgs e)
    {
        e.Handled = true;
        t.Visual.ReleaseMouseCapture();
        t.Icon!.Opacity = 1;
        var (wasDragging, outside) = (_dragging, e.GetPosition(_canvas).Y < _windowHeight - _icon * 2.1);
        (_dragging, _pressed) = (false, null);
        if (!wasDragging) { if (t.Visual.IsMouseOver) Click(t); return; }
        t.Bounce.Y = 0;
        if (outside && t.Item is { Pinned: true, Kind: DockKind.App }) _model.SetPinned(t.Item, false);
        _engine.SaveSettings();
        _kTarget = 0;
        Wake();
    }

    /// <summary>Sabitlenmiş ikonu yatay sürükleme sırasını değiştirir, yukarı sürükleyip bırakma Dock'tan çıkarır.</summary>
    private void Drag(Point p)
    {
        if (!_pressed!.Item.Pinned) return;
        _dragging = true;
        Hover(null);
        _kTarget = 0;
        _pressed.Bounce.Y = Math.Min(0, p.Y - _pressPoint.Y);
        Wake();
        var pins = _tiles.Where(t => t.Item.Pinned && !t.Leaving).ToList();
        var target = Math.Clamp((int)((p.X - _origin) / (_icon + Gap)), 0, pins.Count - 1);
        if (pins[target] != _pressed) _model.Move(_pressed.Item.Key, target);
    }

    private void Click(Tile t)
    {
        Popover.CloseCurrent();
        var i = t.Item;
        if (i.Kind == DockKind.Launchpad) { _engine.ToggleLaunchpad(_monitor); return; }
        if (!i.Running)
        {
            _model.Launch(i);
            if (i.IsApp) StartBounce(t);
            return;
        }
        // Etkin uygulamanın ikonuna yeniden tıklamak küçültülmüş penceresini açar, yoksa sıradaki penceresine geçer
        var active = _engine.Tracker.Active;
        var front = i.Windows.Any(w => w.Hwnd == active);
        var visible = i.Windows.Where(w => !Native.IsIconic(w.Hwnd)).ToList();
        if ((visible.Count == 0 || front) && i.Windows.FirstOrDefault(w => Native.IsIconic(w.Hwnd)) is { } small) { _engine.RestoreWindow(small.Hwnd); return; }
        var next = front && visible.Count > 1 ? visible[^1] : visible[0];
        WindowTracker.Activate(next.Hwnd);
    }

    /// <summary>Penceresinin sahibi olan ikonun ekrandaki yeri (küçültme animasyonunun hedefi).</summary>
    public RECT? IconRect(IntPtr hwnd)
    {
        if (!IsVisible || _hide > .5 || _tiles.Find(t => t.Icon != null && !t.Leaving && t.Item.Windows.Any(w => w.Hwnd == hwnd)) is not { } t) return null;
        Point a = t.Icon!.PointToScreen(new Point(0, 0)), b = t.Icon.PointToScreen(new Point(t.Icon.ActualWidth, t.Icon.ActualHeight));
        return b.X - a.X < 8 ? null : new RECT((int)a.X, (int)a.Y, (int)b.X, (int)b.Y);
    }

    /// <summary>Uygulama dikkat istiyor (yeni mesaj gibi): ikonu birkaç kez zıplar.</summary>
    public void Attention(IntPtr hwnd)
    {
        if (_tiles.Find(t => t.Icon != null && t.Item.Windows.Any(w => w.Hwnd == hwnd)) is not { } t || DateTime.UtcNow - t.Asked < TimeSpan.FromSeconds(12)) return;
        t.Asked = DateTime.UtcNow; // Windows her yanıp sönmede yeniden bildirir: ikon durmadan zıplamasın
        StartBounce(t, 1.6);
    }

    private void StartBounce(Tile t, double seconds = 9)
    {
        t.BounceUntil = DateTime.UtcNow.AddSeconds(seconds);
        if (t.Bouncing) return;
        t.Bouncing = true;
        void Once()
        {
            var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(640) };
            a.KeyFrames.Add(new EasingDoubleKeyFrame(-_icon * .5, KeyTime.FromPercent(.5), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            a.Completed += (_, _) =>
            {
                if (DateTime.UtcNow < t.BounceUntil) { Once(); return; }
                t.Bounce.BeginAnimation(TranslateTransform.YProperty, null);
                t.Bouncing = false;
            };
            t.Bounce.BeginAnimation(TranslateTransform.YProperty, a);
        }
        Once();
    }

    // ---- Menü ve sürükle-bırak ----

    private void ShowMenu(Tile t)
    {
        var i = t.Item;
        var list = new List<MenuEntry>();
        if (i.Windows.Count > 0)
        {
            list.AddRange(i.Windows.Take(12).Select(w => new MenuEntry(w.Title, () => WindowTracker.Activate(w.Hwnd), Checked: w.Hwnd == _engine.Tracker.Active)));
            list.Add(MenuEntry.Separator);
        }
        switch (i.Kind)
        {
            case DockKind.Trash:
                list.Add(new("Aç", RecycleBin.Open));
                list.Add(new("Çöp Sepetini Boşalt", () => _engine.ConfirmEmptyTrash(_monitor), Enabled: _engine.Trash.Full));
                break;
            case DockKind.Launchpad:
                list.Add(new("Launchpad'i Göster", () => _engine.ToggleLaunchpad(_monitor)));
                break;
            case DockKind.Downloads:
                list.Add(new("Klasörü Aç", () => _model.Launch(i)));
                break;
            default:
                list.Add(new(i.Running ? "Yeni Pencere" : "Aç", () => { _model.Launch(i); if (!i.Running) StartBounce(t); }));
                break;
        }
        if (i.Kind is DockKind.App or DockKind.Launchpad or DockKind.Browser or DockKind.Settings)
            list.Add(new("Dock'ta Tut", () => { _model.SetPinned(i, !i.Pinned); _engine.SaveSettings(); }, Checked: i.Pinned));
        if (i.Running)
        {
            list.Add(MenuEntry.Separator);
            list.Add(new("Gizle", () => i.Windows.ForEach(w => WindowTracker.Minimize(w.Hwnd))));
            list.Add(new("Çık", () => i.Windows.ForEach(w => WindowTracker.CloseWindow(w.Hwnd))));
        }
        list.Add(MenuEntry.Separator);
        list.Add(new("Dock Ayarları…", _engine.OpenSettings));
        Hover(null);
        var top = t.Visual.PointToScreen(new Point(((Canvas)t.Visual).Width / 2, 0));
        MacMenu.Show(_monitor, t, list, (int)top.X, (int)top.Y - _monitor.Px(8), above: true, center: true);
        void Closed()
        {
            if (Popover.Current != null) return;
            Popover.CurrentChanged -= Closed;
            if (IsMouseOver) return;
            _kTarget = 0;
            if (_engine.Settings.DockAutoHide) _hideTarget = 1;
            Wake();
        }
        Popover.CurrentChanged += Closed;
    }

    private Tile? TileAt(DragEventArgs e)
    {
        var x = e.GetPosition(_canvas).X - _origin;
        for (var i = 0; i < _tiles.Count; i++) if (x >= _lefts[i] && x < _lefts[i] + _sizes[i]) return _tiles[i];
        return null;
    }

    private void OnDragOver(object s, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = !e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.None : TileAt(e)?.Item.Kind == DockKind.Trash ? DragDropEffects.Move : DragDropEffects.Link;
        if (!e.AllowedEffects.HasFlag(e.Effects)) e.Effects = e.AllowedEffects & DragDropEffects.Copy;
    }

    private void OnDrop(object s, DragEventArgs e)
    {
        e.Handled = true;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
        var t = TileAt(e);
        if (t?.Item.Kind == DockKind.Trash)
        {
            _engine.Trash.Move(files);
            e.Effects = DragDropEffects.None; // taşımayı biz yaptık; kaynak uygulama ayrıca silmesin
            return;
        }
        var apps = files.Where(f => System.IO.Path.GetExtension(f).ToLowerInvariant() is ".exe" or ".lnk").ToList();
        if (apps.Count > 0)
        {
            apps.ForEach(f => _model.PinEntry(AppIndex.FromFile(f)));
            _engine.SaveSettings();
        }
        else if (t?.Item.Entry?.Exe is { } exe) Power.Open(exe, string.Join(' ', files.Select(f => $"\"{f}\"")));
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_ticking) CompositionTarget.Rendering -= Tick;
        base.OnClosed(e);
    }
}
