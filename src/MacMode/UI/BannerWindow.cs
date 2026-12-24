using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MacMode.Interop;

namespace MacMode.UI;

/// <summary>Sağ üstten kayan bildirim (zamanlayıcı, hatırlatma, Görsel Zeka). Tıklanınca ya da süresi dolunca gider.</summary>
internal sealed class BannerWindow : ShellWindow
{
    private const double Wide = 344, Pad = 30;
    private static BannerWindow? _open;
    private readonly TranslateTransform _move = new(Wide + Pad, 0);
    private readonly Grid _panel;
    private readonly DispatcherTimer _hide = new();
    private bool _leaving;

    private BannerWindow(MonitorInfo m, string title, string text, string icon, double seconds) : base(activatable: false, perPixelAlpha: true)
    {
        Title = "Bildirim";
        Theme.Refresh(Engine.Current.Settings.Appearance);
        _hide.Interval = TimeSpan.FromSeconds(seconds);
        var image = new Image { Source = IconService.Named(icon), Width = 38, Height = 38 };
        var lines = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = Wide - 80, Children = { Ui.Text(title, 13, Theme.Text, FontWeights.SemiBold), Ui.Text(text, 12.5, Theme.SubText) } };
        var body = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12), Children = { image, lines } };
        int w = m.Px(Wide), h = m.Px(62), x = m.Bounds.Right - w - m.Px(10), y = m.Bounds.Top + m.Px(MenuBarWindow.BarHeight + 8), p = m.Px(Pad);
        _panel = Ui.GlassPanel(Glass.Capture(new RECT(x, y, x + w, y + h)), 20, body);
        _panel.Margin = new Thickness(Pad);
        _panel.RenderTransform = _move;
        Ui.OnClick(_panel, Leave);
        Content = _panel;
        Place(new RECT(x - p, y - p, x + w + p, y + h + p));
        _hide.Tick += (_, _) => Leave();
    }

    public static void Show(MonitorInfo m, string title, string text, string icon = "clock", double seconds = 12)
    {
        _open?.Close();
        var w = _open = new BannerWindow(m, title, text, icon, seconds);
        w.Closed += (_, _) => { w._hide.Stop(); if (_open == w) _open = null; };
        w.Show();
        w._hide.Start();
        Frames.Run(420, t => w._move.X = (Wide + Pad) * (1 - Frames.EaseOut(t)));
    }

    private void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        Frames.Run(260, t => { _move.X = (Wide + Pad) * Frames.EaseInOut(t); _panel.Opacity = 1 - t * .5; }, Close);
    }

    public static void Shutdown() => _open?.Close();
}
