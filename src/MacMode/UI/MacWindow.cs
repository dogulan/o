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
            t.Margin = new Thickness(13, 13, 0, 0);
            root.Children.Add(t);
        }
        var frame = new Grid
        {
            Margin = new Thickness(Pad),
            Children =
            {
                new Border { CornerRadius = new CornerRadius(12), Background = Theme.PanelSolid, Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 10, Direction = 270, Opacity = .4 } },
                new Border { CornerRadius = new CornerRadius(12), Background = Theme.PanelSolid, BorderBrush = Theme.Hairline, BorderThickness = new Thickness(.8) },
                root,
            },
        };
        frame.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        System.Windows.Documents.TextElement.SetFontFamily(root, Theme.Font);
        root.UseLayoutRounding = true;
        root.Measure(new Size(width, double.PositiveInfinity));
        Content = frame;
        int w = m.Px(width + 2 * Pad), h = m.Px((height ?? root.DesiredSize.Height) + 2 * Pad);
        int x = m.Bounds.Left + (m.Bounds.Width - w) / 2, y = m.Bounds.Top + (int)((m.Bounds.Height - h) * .42);
        Place(new RECT(x, y, x + w, y + h));
    }

    public void Present()
    {
        Show();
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
