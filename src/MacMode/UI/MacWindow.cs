using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using MacMode.Interop;

namespace MacMode.UI;

/// <summary>Trafik ışıklı, yuvarlak köşeli, sürüklenebilir macOS penceresi (Hakkında, Ayarlar, uyarılar).</summary>
internal class MacWindow : ShellWindow
{
    private const double Pad = 40;
    /// <summary>macOS 27: tüm pencerelerde aynı köşe yarıçapı.</summary>
    protected const double Corner = 18;
    private readonly ScaleTransform _zoom = new(1, 1);
    private Grid? _frame;
    private bool _leaving;

    public MacWindow(bool topmost) : base(activatable: true, perPixelAlpha: true)
    {
        Topmost = topmost;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    protected void Build(MonitorInfo m, FrameworkElement body, double width, bool lights, double? height = null)
    {
        Theme.Refresh(Engine.Current.Settings.Appearance);
        var root = new Grid { Width = width };
        if (height is { } fixedHeight) root.Height = fixedHeight;
        root.Children.Add(body);
        if (lights)
        {
            var t = Ui.TrafficLights(Close, null, null);
            t.HorizontalAlignment = HorizontalAlignment.Left;
            t.VerticalAlignment = VerticalAlignment.Top;
            t.Margin = new Thickness(15, 15, 0, 0);
            root.Children.Add(t);
        }
        var frame = new Grid
        {
            Margin = new Thickness(Pad),
            Children =
            {
                new Border { CornerRadius = new CornerRadius(Corner), Background = Theme.PanelSolid, Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 10, Direction = 270, Opacity = .4 } },
                new Border { CornerRadius = new CornerRadius(Corner), Background = Theme.PanelSolid },
                root,
                new Border { CornerRadius = new CornerRadius(Corner), BorderBrush = Theme.Hairline, BorderThickness = new Thickness(.8), IsHitTestVisible = false },
            },
        };
        (_frame, frame.RenderTransform, frame.RenderTransformOrigin, frame.Opacity) = (frame, _zoom, new Point(.5, .5), 0);
        frame.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        System.Windows.Documents.TextElement.SetFontFamily(root, Theme.Font);
        root.UseLayoutRounding = true;
        root.Measure(new Size(width, double.PositiveInfinity));
        Content = frame;
        int w = m.Px(width + 2 * Pad), h = m.Px((height ?? root.DesiredSize.Height) + 2 * Pad);
        int x = m.Bounds.Left + (m.Bounds.Width - w) / 2, y = m.Bounds.Top + (int)((m.Bounds.Height - h) * .42);
        Place(new RECT(x, y, x + w, y + h));
    }

    /// <summary>Köşelere kadar uzanan, duvar kağıdının rengini geçiren kenar çubuğu.</summary>
    protected static Grid Sidebar(MonitorInfo m, double width, FrameworkElement child)
    {
        var r = new CornerRadius(Corner, 0, 0, Corner);
        var b = m.Bounds;
        var behind = new RECT(b.Left + b.Width / 5, b.Top + b.Height / 5, b.Left + b.Width * 2 / 5, b.Bottom - b.Height / 5);
        return new Grid
        {
            Width = width, HorizontalAlignment = HorizontalAlignment.Left,
            Children =
            {
                new Border { CornerRadius = r, Background = Glass.ForRegion(m, behind) },
                new Border { CornerRadius = r, Background = Theme.SidebarTint, BorderBrush = Theme.Hairline, BorderThickness = new Thickness(0, 0, .8, 0) },
                child,
            },
        };
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_leaving || _frame == null || !IsVisible) return;
        _leaving = true;
        e.Cancel = true;
        IsHitTestVisible = false;
        Frames.Run(150, t => { _frame.Opacity = 1 - t; _zoom.ScaleX = _zoom.ScaleY = 1 - .06 * Frames.EaseInOut(t); }, Close);
    }

    /// <summary>Animasyonsuz kapanış (çıkışta ya da pencere hemen yeniden açılacaksa).</summary>
    public void CloseNow() { _leaving = true; Close(); }

    public void Present()
    {
        var first = !IsVisible;
        Show();
        if (first && _frame is { } f) Frames.Run(230, t => { f.Opacity = Math.Min(1, t * 1.8); _zoom.ScaleX = _zoom.ScaleY = .88 + .12 * Frames.Spring(t); });
        Native.SetForegroundWindow(Hwnd);
        Activate();
    }
}

/// <summary>macOS uyarı kutusu.</summary>
internal sealed class AlertWindow : MacWindow
{
    private AlertWindow() : base(topmost: true) { }

    public static void Ask(MonitorInfo m, string title, string message, string action, Action confirmed, string? cancel = "Vazgeç")
    {
        Theme.Refresh(Engine.Current.Settings.Appearance);
        var w = new AlertWindow();
        TextBlock Line(string s, double size, FontWeight weight, Brush b) => new()
        {
            Text = s, FontSize = size, FontWeight = weight, Foreground = b, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 10, 0, 0),
        };
        void Ok() { w.Close(); confirmed(); }
        var buttons = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(Ui.Button(action, Ok, primary: true));
        if (cancel != null) { var c = Ui.Button(cancel, w.Close); c.Margin = new Thickness(0, 8, 0, 0); buttons.Children.Add(c); }
        w.KeyDown += (_, e) => { if (e.Key == Key.Enter) Ok(); };
        w.Build(m, new StackPanel
        {
            Margin = new Thickness(18, 20, 18, 18),
            Children =
            {
                new System.Windows.Shapes.Path { Data = Theme.AppleLogo, Fill = Theme.Text, Stretch = Stretch.Uniform, Height = 46, HorizontalAlignment = HorizontalAlignment.Center },
                Line(title, 13.5, FontWeights.Bold, Theme.Text), Line(message, 11.5, FontWeights.Normal, Theme.Text), buttons,
            },
        }, 262, lights: false);
        w.Present();
    }
}
