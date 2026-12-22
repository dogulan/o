using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>Tam ekran uygulama ızgarası.</summary>
internal sealed class LaunchpadWindow : FadeWindow
{
    private readonly MonitorInfo _monitor;
    private readonly Engine _engine;
    private readonly TextBox _search;
    private readonly TextBlock _hint;
    private readonly Canvas _pages = new() { ClipToBounds = false };
    private readonly TranslateTransform _scroll = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly ScaleTransform _zoom = new(1.08, 1.08);
    private readonly double _w, _h, _top = 118, _bottom = 130;
    private readonly int _columns, _rows;
    private List<AppEntry> _shown = [];
    private int _page, _selected = -1;
    private Action? _cancelScroll;
    private DateTime _lastWheel;
    private bool _closing;
    private readonly Dictionary<int, FrameworkElement> _built = [];
    /// <summary>Uygulama seçilmeden kapatıldı.</summary>
    public Action? Cancelled { get; init; }

    public LaunchpadWindow(MonitorInfo m, Engine engine) : base(activatable: true)
    {
        (_monitor, _engine) = (m, engine);
        (_w, _h) = (m.WidthDip, m.HeightDip);
        _columns = _w >= 1300 ? 7 : _w >= 900 ? 6 : 5;
        _rows = Math.Clamp((int)((_h - _top - _bottom) / 132), 3, 5);
        Title = "Launchpad";

        _search = new TextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Theme.White, CaretBrush = Theme.White, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(28, 0, 8, 0), FocusVisualStyle = null,
        };
        _hint = Ui.Text("Ara", 13, Theme.B(0x99FFFFFF));
        _hint.Margin = new Thickness(30, 0, 0, 0);
        _hint.IsHitTestVisible = false;
        var glass = Glyph.Make("search", 14, Theme.B(0xB3FFFFFF));
        glass.HorizontalAlignment = HorizontalAlignment.Left;
        glass.Margin = new Thickness(9, 0, 0, 0);
        var box = new Border
        {
            Width = 270, Height = 32, CornerRadius = new CornerRadius(16), Background = Theme.B(0x2EFFFFFF), BorderBrush = Theme.B(0x40FFFFFF), BorderThickness = new Thickness(.8),
            VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 44, 0, 0),
            Child = new Grid { Children = { glass, _hint, _search } },
        };
        _search.TextChanged += (_, _) => { _hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; Filter(); };

        _dots.Margin = new Thickness(0, 0, 0, 98);
        _pages.RenderTransform = _scroll;
        var grid = new Grid { Children = { _pages }, RenderTransform = _zoom, RenderTransformOrigin = new Point(.5, .5) };
        Content = new Grid
        {
            Background = Glass.ScreenImage(m) is { } img ? new ImageBrush(img) { Stretch = Stretch.Fill } : Theme.B(0xFF2A3345),
            Children = { new Border { Background = Theme.B(0x4D0A0C14) }, grid, box, _dots },
        };
        MouseLeftButtonUp += (_, _) => Dismiss(); // boş alana tıklama
        MouseWheel += (_, e) => Wheel(e.Delta);
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => Dismiss();
        Filter();
        Place(m.Bounds);
    }

    public async void Open()
    {
        Show();
        Native.SetForegroundWindow(Hwnd);
        Activate();
        _search.Focus();
        // macOS: uygulamalar ekranın önünden yerlerine iner, arka plan aynı anda bulanıklaşır
        Frames.Run(380, t => { _zoom.ScaleX = _zoom.ScaleY = 1.32 - .32 * Frames.EaseOut(t); _pages.Opacity = Math.Min(1, t * 1.5); });
        await FadeTo(1, 240);
    }

    public async void Dismiss(Action? then = null)
    {
        if (_closing) return;
        _closing = true;
        if (then != null) then(); else if (IsActive) Cancelled?.Invoke();
        Frames.Run(230, t => { _zoom.ScaleX = _zoom.ScaleY = 1 + .22 * Frames.EaseInOut(t); _pages.Opacity = 1 - t; });
        await FadeTo(0, 220);
        Close();
    }

    private int PerPage => _columns * _rows;
    private int PageCount => Math.Max(1, (_shown.Count + PerPage - 1) / PerPage);

    private void Filter()
    {
        var q = SearchRanker.Fold(_search.Text.Trim());
        _shown = q.Length == 0 ? [.. _engine.Apps.All]
            : [.. _engine.Apps.All.Select(a => (a, s: SearchRanker.Score(q, a.Folded))).Where(x => x.s > 0).OrderByDescending(x => x.s).Select(x => x.a)];
        _selected = q.Length > 0 && _shown.Count > 0 ? 0 : -1;
        _pages.Children.Clear();
        _built.Clear();
        _cancelScroll?.Invoke();
        _page = 0;
        _scroll.X = 0;
        Build(0);
        BuildDots();
        if (_shown.Count == 0)
        {
            var none = Ui.Text(_engine.Apps.All.Count == 0 ? "Uygulamalar yükleniyor…" : "Sonuç Yok", 24, Theme.B(0xB3FFFFFF), FontWeights.Medium);
            none.Width = _w;
            none.TextAlignment = TextAlignment.Center;
            Canvas.SetTop(none, _h * .42);
            _pages.Children.Add(none);
        }
        else if (q.Length == 0) Dispatcher.BeginInvoke(() => Build(1), System.Windows.Threading.DispatcherPriority.Background);
    }

    /// <summary>Sayfalar yalnızca gerektiğinde oluşturulur.</summary>
    private void Build(int page)
    {
        if (page < 0 || page >= PageCount || _built.ContainsKey(page)) return;
        double side = Math.Max(60, _w * .085), cw = (_w - 2 * side) / _columns, ch = (_h - _top - _bottom) / _rows, icon = Math.Min(88, ch * .64);
        var c = new Canvas { Width = _w, Height = _h };
        for (var i = page * PerPage; i < Math.Min(_shown.Count, (page + 1) * PerPage); i++)
        {
            var (app, index, slot) = (_shown[i], i, i - page * PerPage);
            var img = new Image { Width = icon, Height = icon, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            IconService.Load(app, s => img.Source = s);
            var name = Ui.Text(app.Name, 12.5, Theme.White, FontWeights.Medium);
            name.TextAlignment = TextAlignment.Center;
            name.Margin = new Thickness(0, 7, 0, 0);
            var cell = new HitBorder
            {
                Width = cw - 10, Background = index == _selected ? Theme.B(0x30FFFFFF) : Brushes.Transparent, CornerRadius = new CornerRadius(12), Padding = new Thickness(6, 8, 6, 8),
                Child = new StackPanel { Children = { img, name } },
            };
            System.Windows.Automation.AutomationProperties.SetName(cell, app.Name);
            cell.MouseLeftButtonDown += (_, e) => { img.Opacity = .65; e.Handled = true; };
            cell.MouseLeave += (_, _) => img.Opacity = 1;
            Ui.OnClick(cell, () => Launch(app));
            Canvas.SetLeft(cell, side + slot % _columns * cw + 5);
            Canvas.SetTop(cell, _top + slot / _columns * ch);
            c.Children.Add(cell);
        }
        Canvas.SetLeft(c, page * _w);
        _built[page] = c;
        _pages.Children.Add(c);
    }

    private void Launch(AppEntry a) => Dismiss(() => AppIndex.Launch(a));

    private void BuildDots()
    {
        _dots.Children.Clear();
        if (PageCount < 2) return;
        for (var i = 0; i < PageCount; i++)
        {
            var p = i;
            var hit = new Border { Padding = new Thickness(6), Background = Brushes.Transparent, Child = new Ellipse { Width = 7, Height = 7, Fill = i == _page ? Theme.White : Theme.B(0x59FFFFFF) } };
            hit.MouseLeftButtonDown += (_, e) => e.Handled = true;
            Ui.OnClick(hit, () => Go(p));
            _dots.Children.Add(hit);
        }
    }

    private void Go(int page)
    {
        page = Math.Clamp(page, 0, PageCount - 1);
        if (page == _page) return;
        _page = page;
        for (var i = page - 1; i <= page + 1; i++) Build(i);
        BuildDots();
        _cancelScroll?.Invoke();
        double from = _scroll.X, to = -page * _w;
        _cancelScroll = Frames.Run(340, t => _scroll.X = from + (to - from) * Frames.EaseOut(t));
    }

    private void Wheel(int delta)
    {
        // Dokunmatik yüzeyin olay yağmuru tek sayfa sayılsın
        if ((DateTime.UtcNow - _lastWheel).TotalMilliseconds < 260) return;
        _lastWheel = DateTime.UtcNow;
        Go(_page - Math.Sign(delta));
    }

    private void OnKey(object s, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when _search.Text.Length > 0: _search.Clear(); break;
            case Key.Escape: Dismiss(); break;
            case Key.Enter: if (_selected >= 0 && _selected < _shown.Count) Launch(_shown[_selected]); break;
            case Key.PageDown: Go(_page + 1); break;
            case Key.PageUp: Go(_page - 1); break;
            case Key.Right: Select(1); break;
            case Key.Left: Select(-1); break;
            case Key.Down: Select(_columns); break;
            case Key.Up: Select(-_columns); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Select(int step)
    {
        if (_shown.Count == 0) return;
        Highlight(false);
        _selected = _selected < 0 ? _page * PerPage : Math.Clamp(_selected + step, 0, _shown.Count - 1);
        Go(_selected / PerPage);
        Highlight(true);
    }

    private void Highlight(bool on)
    {
        if (_selected >= 0 && _built.TryGetValue(_selected / PerPage, out var p) && ((Canvas)p).Children[_selected % PerPage] is Border b)
            b.Background = on ? Theme.B(0x30FFFFFF) : Brushes.Transparent;
    }
}
