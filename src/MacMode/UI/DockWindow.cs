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
        public DateTime BounceUntil;
        public bool Bouncing;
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
        var r = new CornerRadius(19);
        _panelGlass.CornerRadius = r;
        _panel.Children.Add(new Border { CornerRadius = r, Background = Theme.B(0x01000000), Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = .3 } });
        _panel.Children.Add(_panelGlass);
        _panel.Children.Add(new Border { CornerRadius = r, Background = Theme.Dark ? Theme.B(0x66202024) : Theme.B(0x59FFFFFF), BorderBrush = Theme.B(0x2E000000), BorderThickness = new Thickness(.6) });
        _panel.Children.Add(new Border { CornerRadius = new CornerRadius(18.2), Margin = new Thickness(.8), BorderBrush = Theme.B(Theme.Dark ? 0x3DFFFFFF : 0x80FFFFFF), BorderThickness = new Thickness(.8) });

        _labelText = Ui.Text("", 13, Theme.Text, FontWeights.Medium);
        _label = new Border
        {
            Child = _labelText, Padding = new Thickness(12, 5, 12, 6), CornerRadius = new CornerRadius(7), Background = Theme.PanelSolid, BorderBrush = Theme.Hairline, BorderThickness = new Thickness(.8),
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

        var old = _tiles.ToDictionary(t => t.Item.Key);
        var sizeChanged = Math.Abs(icon - _icon) > .01;
        _icon = icon;
        _tiles.Clear();
        foreach (var i in items)
        {
            if (old.Remove(i.Key, out var t)) t.Item = i;
            else { t = Create(i); _canvas.Children.Add(t.Visual); }
            t.Base = i.Kind == DockKind.Separator ? 13 : _icon + Gap;
            t.Dot.Visibility = i.Running ? Visibility.Visible : Visibility.Collapsed;
            if (i.Running && t.Bouncing) t.BounceUntil = DateTime.MinValue; // pencere geldi: zıplamayı bitir
            _tiles.Add(t);
        }
        foreach (var t in old.Values) _canvas.Children.Remove(t.Visual);
        if (_hover != null && !_tiles.Contains(_hover)) Hover(null);

        _widths = [.. _tiles.Select(t => t.Base)];
        (_lefts, _sizes) = (new double[_widths.Length], new double[_widths.Length]);
        _baseWidth = _widths.Sum();
        var overflow = DockMath.MaxOverflow(mag, Radius);
        var width = Math.Min(_monitor.WidthDip, _baseWidth + 2 * (PadX + overflow + 22));
        var height = Bottom + PadBottom + PadTop + _icon * mag + LabelRoom;
        if (sizeChanged || Math.Abs(width - _windowWidth) > .5)
        {
            (_windowWidth, _windowHeight) = (width, height);
            int w = _monitor.Px(width), h = _monitor.Px(height), x = _monitor.Bounds.Left + (_monitor.Bounds.Width - w) / 2;
            Place(new RECT(x, _monitor.Bounds.Bottom - h, x + w, _monitor.Bounds.Bottom));
        }
        _origin = (_windowWidth - _baseWidth) / 2;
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

    private void SetIcon(Tile t)
    {
        var named = t.Item.Kind switch
        {
            DockKind.Finder => "finder", DockKind.Launchpad => "launchpad", DockKind.Browser => "browser", DockKind.Settings => "settings", DockKind.Downloads => "folder",
            DockKind.Trash => _engine.Trash.Full ? "trash-full" : "trash", _ => null,
        };
        if (named != null) t.Icon!.Source = IconService.Named(named);
        else if (t.Item.Entry is { } e) IconService.Load(e, i => t.Icon!.Source = i);
    }

    /// <summary>Çöp doldu/boşaldı ya da gün değişti (Takvim ikonu).</summary>
    public void RefreshDynamicIcons()
    {
        foreach (var t in _tiles.Where(t => t.Item.Kind == DockKind.Trash || t.Item.Entry is { } e && IconService.ArtFor(e.Aumid, e.Exe) == "calendar")) SetIcon(t);
    }

    // ---- Yerleşim ----

    private void Arrange()
    {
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
        if (k == _k && hide == _hide && !_dirty)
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
        var pins = _tiles.Where(t => t.Item.Pinned).ToList();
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
        // Etkin uygulamanın ikonuna yeniden tıklamak sıradaki penceresine geçer
        var active = _engine.Tracker.Active;
        var visible = i.Windows.Where(w => !Native.IsIconic(w.Hwnd)).ToList();
        if (visible.Count == 0) { WindowTracker.Activate(i.Windows[0].Hwnd); return; }
        var next = i.Windows.Any(w => w.Hwnd == active) && visible.Count > 1 ? visible[^1] : visible[0];
        WindowTracker.Activate(next.Hwnd);
    }

    private void StartBounce(Tile t)
    {
        t.BounceUntil = DateTime.UtcNow.AddSeconds(9);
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
