using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MacMode.Core;
using MacMode.Interop;

namespace MacMode.UI;

/// <summary>Sohbet balonları ve altındaki "Siri'ye Sor" alanı. Hem yüzen panel hem Siri uygulaması bunu kullanır.</summary>
internal sealed class SiriView : DockPanel
{
    private readonly Siri _siri;
    private readonly MonitorInfo _monitor;
    private readonly Brush _ink, _sub, _bubble, _field, _edge;
    private readonly StackPanel _list = new() { Margin = new Thickness(18, 8, 18, 14), VerticalAlignment = VerticalAlignment.Bottom };
    private readonly ScrollViewer _scroll;
    private readonly TextBox _box;
    private readonly TextBlock _hint;
    private readonly Border _send;
    private readonly FrameworkElement _sendIcon, _micIcon;
    private int _shown;
    private SiriChat? _chat;

    public SiriView(Siri siri, MonitorInfo m, bool dark)
    {
        (_siri, _monitor) = (siri, m);
        _ink = dark ? Theme.B(0xF5FFFFFF) : Theme.Text;
        _sub = dark ? Theme.B(0x99FFFFFF) : Theme.SubText;
        _bubble = dark || Theme.Dark ? Theme.B(0x40FFFFFF) : Theme.B(0x14000000);
        _field = dark || Theme.Dark ? Theme.B(0x1FFFFFFF) : Theme.B(0xB3FFFFFF);
        _edge = dark || Theme.Dark ? Theme.B(0x59FFFFFF) : Theme.B(0x26000000);
        LastChildFill = true;

        _box = new TextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = _ink, CaretBrush = _ink, FontSize = 14, FontFamily = Theme.Font, VerticalContentAlignment = VerticalAlignment.Center,
            FocusVisualStyle = null, TextWrapping = TextWrapping.Wrap, MaxHeight = 110, MaxLength = 4000, AcceptsReturn = true, Margin = new Thickness(12, 0, 10, 0),
        };
        System.Windows.Automation.AutomationProperties.SetName(_box, "Siri'ye Sor");
        _hint = Ui.Text("Siri'ye Sor", 14, _sub);
        _hint.Margin = new Thickness(15, 0, 0, 0);
        _hint.IsHitTestVisible = false;
        var plus = Ui.Round("plus", 34, _ink, _bubble, () => { _siri.New(); _box.Focus(); }, "Yeni sohbet");
        (_sendIcon, _micIcon) = (Glyph.Make("up", 17, _ink), Glyph.Make("mic", 17, _ink));
        _send = Ui.Round("mic", 34, _ink, _bubble, Send, "Dikte");
        _send.Child = _micIcon;
        var capsule = new Border { CornerRadius = new CornerRadius(17), MinHeight = 34, Background = _field, BorderBrush = _edge, BorderThickness = new Thickness(.9), Margin = new Thickness(9, 0, 9, 0), Child = new Grid { Children = { _hint, _box } } };
        capsule.MouseLeftButtonDown += (_, e) => { _box.Focus(); e.Handled = true; };
        var row = new DockPanel { Margin = new Thickness(14, 6, 14, 14) };
        SetDock(plus, Dock.Left);
        SetDock(_send, Dock.Right);
        plus.VerticalAlignment = _send.VerticalAlignment = VerticalAlignment.Bottom;
        row.Children.Add(plus);
        row.Children.Add(_send);
        row.Children.Add(capsule);
        SetDock(row, Dock.Bottom);
        Children.Add(row);
        _scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        Children.Add(_scroll);

        _box.TextChanged += (_, _) =>
        {
            var empty = _box.Text.Length == 0;
            _hint.Visibility = empty ? Visibility.Visible : Visibility.Hidden;
            _send.Child = empty ? _micIcon : _sendIcon;
            System.Windows.Automation.AutomationProperties.SetName(_send, empty ? "Dikte" : "Gönder");
        };
        _box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
            e.Handled = true;
            if (_box.Text.Trim().Length > 0) Send();
        };
        Loaded += (_, _) => { _siri.Changed -= Refresh; _siri.Changed += Refresh; Refresh(); };
        Unloaded += (_, _) => _siri.Changed -= Refresh;
    }

    public new void Focus() => _box.Focus();

    /// <summary>Metni alana koyar, imleci başa alır: kullanıcı sorusunu önüne yazar.</summary>
    public void Draft(string text)
    {
        _box.Text = "\n\n" + (text.Length > 3800 ? text[..3800] : text);
        _box.CaretIndex = 0;
        _box.Focus();
        _box.ScrollToHome();
    }

    private void Send()
    {
        var text = _box.Text;
        if (text.Trim().Length == 0)
        {
            // Windows'un sesle yazması Türkçe bilir ve yazıyı odaktaki alana döker
            _box.Focus();
            Native.SendKeys(0x5B, 'H');
            return;
        }
        if (_siri.Busy) return;
        _box.Clear();
        _ = _siri.Ask(text, _monitor);
    }

    private void Refresh()
    {
        var c = _siri.Current;
        if (c != _chat) { (_chat, _shown) = (c, 0); }
        var fresh = _shown > 0 || c.Messages.Count <= 1;
        _list.Children.Clear();
        if (c.Messages.Count == 0) { Empty(); _shown = 0; return; }
        for (var i = 0; i < c.Messages.Count; i++)
        {
            var msg = c.Messages[i];
            FrameworkElement e = msg.Mine ? Mine(msg.Text) : Answer(msg.Text);
            _list.Children.Add(e);
            if (fresh && i >= _shown) Enter(e);
        }
        _shown = c.Messages.Count;
        if (_siri.Busy) _list.Children.Add(Dots());
        else if (_siri.Last is { Actions.Length: > 0 } last)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
            foreach (var (label, run) in last.Actions) row.Children.Add(Chip(label, run));
            _list.Children.Add(row);
        }
        Dispatcher.BeginInvoke(_scroll.ScrollToEnd, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void Empty()
    {
        var icon = Glyph.Make("siri", 44, _sub);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var title = Ui.Text("Nasıl yardımcı olabilirim?", 16, _ink, FontWeights.SemiBold);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.Margin = new Thickness(0, 12, 0, 14);
        var chips = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 340 };
        foreach (var s in new[] { "Neler yapabilirsin?", "Sesi %40 yap", "10 dakikalık zamanlayıcı kur", "Yarın 15:30'da toplantı ekle" })
            chips.Children.Add(Chip(s, () => _ = _siri.Ask(s, _monitor)));
        _list.Children.Add(icon);
        _list.Children.Add(title);
        _list.Children.Add(chips);
    }

    private HitBorder Chip(string label, Action run)
    {
        var b = new HitBorder { CornerRadius = new CornerRadius(14), Background = _bubble, BorderBrush = _edge, BorderThickness = new Thickness(.6), Padding = new Thickness(12, 5, 12, 6), Margin = new Thickness(0, 4, 7, 3), Child = Ui.Text(label, 12.5, _ink, FontWeights.Medium) };
        b.MouseEnter += (_, _) => b.Opacity = .8;
        b.MouseLeave += (_, _) => b.Opacity = 1;
        b.MouseLeftButtonDown += (_, e) => e.Handled = true;
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        Ui.OnClick(b, run);
        return b;
    }

    private Border Mine(string text) => new()
    {
        CornerRadius = new CornerRadius(16, 16, 5, 16), Background = _bubble, Padding = new Thickness(13, 7, 13, 8), Margin = new Thickness(50, 8, 0, 8), HorizontalAlignment = HorizontalAlignment.Right,
        Child = new TextBlock { Text = text, FontSize = 13.5, Foreground = _ink, TextWrapping = TextWrapping.Wrap },
    };

    private TextBox Answer(string text) => new()
    {
        // Yanıt seçilip kopyalanabilir
        Text = text, FontSize = 13.5, FontFamily = Theme.Font, FontWeight = FontWeights.Medium, Foreground = _ink, Background = Brushes.Transparent, BorderThickness = new Thickness(0), TextWrapping = TextWrapping.Wrap,
        IsReadOnly = true, IsTabStop = false, FocusVisualStyle = null, SelectionBrush = Theme.Accent, Padding = new Thickness(0), Margin = new Thickness(-2, 6, 24, 6),
    };

    private StackPanel Dots()
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 10, 0, 10) };
        for (var i = 0; i < 3; i++) p.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = _ink, Margin = new Thickness(0, 0, 5, 0), Opacity = .75 - i * .22 });
        return p;
    }

    private static void Enter(FrameworkElement e)
    {
        var move = new TranslateTransform(0, 14);
        (e.RenderTransform, e.Opacity) = (move, 0);
        Frames.Run(300, t => { e.Opacity = t; move.Y = 14 * (1 - Frames.EaseOut(t)); });
    }
}

/// <summary>Masaüstünde yüzen koyu cam Siri paneli.</summary>
internal sealed class SiriPanel : ShellWindow
{
    private const double Wide = 392, Tall = 552, Pad = 40, Radius = 30;
    private readonly Grid _panel;
    private readonly SiriView _view;
    private bool _closing;
    public Action? Cancelled { get; init; }

    public SiriPanel(MonitorInfo m, Siri siri, Action expand) : base(activatable: true, perPixelAlpha: true)
    {
        Title = "Siri";
        Theme.Refresh(Engine.Current.Settings.Appearance);
        int w = m.Px(Wide), h = Math.Min(m.Px(Tall), m.Bounds.Height - m.Px(MenuBarWindow.BarHeight + 30)), x = m.Bounds.Right - w - m.Px(16), y = m.Bounds.Top + m.Px(MenuBarWindow.BarHeight + 10), p = m.Px(Pad);
        var shot = Glass.Capture(new RECT(x, y, x + w, y + h), dark: true);
        var r = new CornerRadius(Radius);
        // Üstte neredeyse siyah, aşağı doğru saydamlaşan koyu cam
        var tint = Math.Clamp(Engine.Current.Settings.GlassTint, 0, 1);
        var shade = new LinearGradientBrush(Color.FromArgb(0xF2, 8, 8, 10), Color.FromArgb((byte)(0x59 + 0x90 * tint), 16, 16, 20), 90);
        _view = new SiriView(siri, m, dark: true) { Margin = new Thickness(0, 54, 0, 0) };
        var glass = Theme.B(0x2EFFFFFF);
        var close = Ui.Round("close", 32, Theme.White, glass, Dismiss, "Kapat");
        var open = Ui.Round("expand", 32, Theme.White, glass, () => { Dismiss(); expand(); }, "Siri uygulamasında aç");
        (close.HorizontalAlignment, open.HorizontalAlignment) = (HorizontalAlignment.Left, HorizontalAlignment.Right);
        close.VerticalAlignment = open.VerticalAlignment = VerticalAlignment.Top;
        close.Margin = open.Margin = new Thickness(14);
        _panel = new Grid
        {
            Margin = new Thickness(Pad), Opacity = 0,
            Children =
            {
                new Border { CornerRadius = r, Background = Theme.B(0xFF141416), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 36, ShadowDepth = 9, Direction = 270, Opacity = .45 } },
                new Border { CornerRadius = r, Background = shot == null ? Theme.B(0xFF141416) : new ImageBrush(shot) { Stretch = Stretch.Fill } },
                Ui.Lens(shot, Radius),
                new Border { CornerRadius = r, Background = shade, BorderBrush = Theme.B(0x66000000), BorderThickness = new Thickness(.8) },
                new Border { CornerRadius = new CornerRadius(Radius - 1), Margin = new Thickness(.8), BorderBrush = Theme.B(0x3DFFFFFF), BorderThickness = new Thickness(.8) },
                _view, close, open,
            },
        };
        Content = _panel;
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); } };
        Place(new RECT(x - p, y - p, x + w + p, y + h + p));
    }

    public void Open()
    {
        Show();
        Front();
        var zoom = new ScaleTransform(1, 1);
        (_panel.RenderTransform, _panel.RenderTransformOrigin) = (zoom, new Point(1, 0));
        Frames.Run(260, t => { _panel.Opacity = Math.Min(1, t * 2); zoom.ScaleX = zoom.ScaleY = .82 + .18 * Frames.Spring(t); });
    }

    public void Draft(string text) => _view.Draft(text);

    public void Front() { Native.SetForegroundWindow(Hwnd); Activate(); _view.Focus(); }

    public void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        if (IsActive) Cancelled?.Invoke();
        IsHitTestVisible = false;
        Frames.Run(140, t => _panel.Opacity = 1 - t, Close);
    }
}

/// <summary>Siri uygulaması: solda sohbetler, sağda konuşma.</summary>
internal sealed class SiriWindow : MacWindow
{
    private const double Wide = 880, Tall = 580, Side = 300;
    private readonly Siri _siri;
    private readonly StackPanel _chats = new() { Margin = new Thickness(12, 0, 12, 12) };
    private readonly TextBlock _title;
    private readonly SiriView _view;

    public SiriWindow(MonitorInfo m, Siri siri) : base(topmost: false)
    {
        _siri = siri;
        Title = "Siri";
        Theme.Refresh(Engine.Current.Settings.Appearance);
        _title = Ui.Text("", 13.5, Theme.Text, FontWeights.SemiBold);
        _title.Margin = new Thickness(20, 0, 60, 0);
        _title.Height = 52;
        _title.Padding = new Thickness(0, 17, 0, 0);
        _view = new SiriView(siri, m, dark: false);

        var fresh = Ui.Round("plus", 28, Theme.Text, Theme.Card, () => { siri.New(); _view.Focus(); }, "Yeni sohbet başlat");
        fresh.HorizontalAlignment = HorizontalAlignment.Right;
        fresh.VerticalAlignment = VerticalAlignment.Top;
        fresh.Margin = new Thickness(0, 12, 12, 0);
        var scroll = new ScrollViewer { Content = _chats, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, Margin = new Thickness(0, 52, 0, 0) };
        var side = Sidebar(m, Side, new Grid { Children = { scroll, fresh } });
        DockPanel.SetDock(_title, Dock.Top);
        var main = new DockPanel { Margin = new Thickness(Side, 0, 0, 0), Children = { _title, _view } };
        Build(m, new Grid { Children = { side, main } }, Wide, lights: true, height: Tall);
        siri.Changed += Refresh;
        Closed += (_, _) => siri.Changed -= Refresh;
        Refresh();
        Loaded += (_, _) => _view.Focus();
    }

    private void Refresh()
    {
        _title.Text = _siri.Current.Title.Length > 0 ? _siri.Current.Title : "Yeni Sohbet";
        _chats.Children.Clear();
        var pinned = _siri.History.Ordered.Any(c => c.Pinned);
        bool? section = null;
        foreach (var c in _siri.History.Ordered)
        {
            if (section != c.Pinned && pinned)
            {
                var head = Ui.Text(c.Pinned ? "Sabitlenenler" : "Son Sohbetler", 11.5, Theme.SubText, FontWeights.SemiBold);
                head.Margin = new Thickness(6, 8, 0, 5);
                _chats.Children.Add(head);
            }
            section = c.Pinned;
            _chats.Children.Add(Card(c));
        }
        if (_chats.Children.Count > 0) return;
        var none = Ui.Text("Henüz sohbet yok", 12.5, Theme.SubText);
        none.HorizontalAlignment = HorizontalAlignment.Center;
        none.Margin = new Thickness(0, 24, 0, 0);
        _chats.Children.Add(none);
    }

    private HitBorder Card(SiriChat c)
    {
        var on = c == _siri.Current;
        var title = Ui.Text(c.Title, 13, on ? Theme.White : Theme.Text, FontWeights.SemiBold);
        var last = c.Messages.LastOrDefault(m => !m.Mine)?.Text ?? "";
        var detail = new TextBlock { Text = last, FontSize = 11.5, Foreground = on ? Theme.B(0xD9FFFFFF) : Theme.SubText, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 31, Margin = new Thickness(0, 3, 0, 0) };
        var ink = on ? Theme.White : Theme.SubText;
        Border Tool(string glyph, string name, Action a)
        {
            var b = new HitBorder { Width = 22, Height = 22, Background = Brushes.Transparent, Child = Glyph.Make(glyph, 13, ink) };
            b.MouseLeftButtonDown += (_, e) => e.Handled = true;
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            Ui.OnClick(b, a);
            return b;
        }
        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4, -3, -4, 0), Visibility = Visibility.Hidden };
        tools.Children.Add(Tool("pin", c.Pinned ? "Sabitlemeyi kaldır" : "Sabitle", () => _siri.Pin(c)));
        tools.Children.Add(Tool("bin", "Sohbeti sil", () => _siri.Delete(c)));
        DockPanel.SetDock(tools, Dock.Right);
        var card = new HitBorder
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 10, 11), Margin = new Thickness(0, 0, 0, 7), Background = on ? Theme.Accent : Theme.Card,
            Child = new DockPanel { Children = { tools, new StackPanel { Children = { title, detail } } } },
        };
        card.MouseEnter += (_, _) => { tools.Visibility = Visibility.Visible; if (!on) card.Background = Theme.CardHover; };
        card.MouseLeave += (_, _) => { tools.Visibility = Visibility.Hidden; if (!on) card.Background = Theme.Card; };
        card.MouseLeftButtonDown += (_, e) => { e.Handled = true; if (!on) _siri.Select(c); };
        System.Windows.Automation.AutomationProperties.SetName(card, c.Title);
        return card;
    }
}
