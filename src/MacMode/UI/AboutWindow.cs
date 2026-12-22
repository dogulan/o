using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MacMode.Interop;
using MacMode.Sys;
using ShapePath = System.Windows.Shapes.Path;

namespace MacMode.UI;

/// <summary>"Bu Mac Hakkında": gerçek donanım bilgileri.</summary>
internal sealed class AboutWindow : MacWindow
{
    private static AboutWindow? _open;
    private static SystemInfo? _info;

    private AboutWindow() : base(topmost: false) { }

    public static async void Open(MonitorInfo m, Engine engine)
    {
        if (_open != null) { _open.Present(); return; }
        _info ??= await Task.Run(SystemInfo.Read);
        if (_open != null) return;
        Theme.Refresh(engine.Settings.Appearance);
        var w = _open = new AboutWindow { Title = "Bu Mac Hakkında" };
        w.Closed += (_, _) => _open = null;
        w.Build(m, w.Body(_info), 300, lights: true);
        w.Present();
    }

    private StackPanel Body(SystemInfo i)
    {
        var body = new StackPanel { Margin = new Thickness(20, 48, 20, 22) };
        body.Children.Add(i.Laptop ? Laptop() : Desktop());
        var name = new TextBlock { Text = i.Model, FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Theme.Text, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 18, 0, 0) };
        body.Children.Add(name);
        body.Children.Add(new TextBlock { Text = i.Laptop ? "Dizüstü bilgisayar" : "Masaüstü bilgisayar", FontSize = 11, Foreground = Theme.SubText, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 2, 0, 16) });
        Row("Çip", i.Cpu);
        Row("Grafik", i.Gpu);
        Row("Bellek", i.Memory);
        Row("Seri numarası", i.Serial);
        Row("Görünüm", "macOS 27 Golden Gate");
        Row("Mac Mode", typeof(AboutWindow).Assembly.GetName().Version?.ToString(2) ?? "2.0");
        Row("Sistem", i.Windows);
        var more = Ui.Button("Daha Fazla Bilgi…", () => Power.Open("ms-settings:about"));
        more.HorizontalAlignment = HorizontalAlignment.Center;
        more.Margin = new Thickness(0, 16, 0, 0);
        body.Children.Add(more);
        return body;

        void Row(string k, string v)
        {
            var g = new Grid { Margin = new Thickness(0, 2.5, 0, 2.5), ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(94) }, new ColumnDefinition() } };
            g.Children.Add(new TextBlock { Text = k, FontSize = 11.5, FontWeight = FontWeights.Medium, Foreground = Theme.Text, TextAlignment = TextAlignment.Right });
            var val = new TextBlock { Text = v, FontSize = 11.5, Foreground = Theme.SubText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(9, 0, 0, 0) };
            Grid.SetColumn(val, 1);
            g.Children.Add(val);
            body.Children.Add(g);
        }
    }

    private static Brush Screen => Glass.Wallpaper is { } w ? new ImageBrush(w) { Stretch = Stretch.UniformToFill } : new LinearGradientBrush(Theme.C(0xFF5B3FA8), Theme.C(0xFFE8705F), 60);
    private static LinearGradientBrush Metal(uint a, uint b) => new(Theme.C(a), Theme.C(b), 90);

    private static FrameworkElement Laptop()
    {
        var c = new Canvas { Width = 200, Height = 122 };
        Put(c, new Border { Width = 160, Height = 106, CornerRadius = new CornerRadius(8, 8, 2, 2), Background = Theme.B(0xFF0B0B0D), BorderBrush = Theme.B(0xFF8E9196), BorderThickness = new Thickness(1) }, 20, 0);
        Put(c, new Border { Width = 150, Height = 95, CornerRadius = new CornerRadius(4, 4, 0, 0), Background = Screen }, 25, 5.5);
        Put(c, new Border { Width = 24, Height = 5.5, CornerRadius = new CornerRadius(0, 0, 3, 3), Background = Theme.B(0xFF0B0B0D) }, 88, 5);
        Put(c, new ShapePath { Data = Geometry.Parse("M2,106 H198 V109 Q198,115 188,115 H12 Q2,115 2,109 Z"), Fill = Metal(0xFFD9DBDF, 0xFF8D9096) }, 0, 0);
        Put(c, new ShapePath { Data = Geometry.Parse("M84,106 H116 Q116,109.5 112,109.5 H88 Q84,109.5 84,106 Z"), Fill = Theme.B(0xFF9EA1A7) }, 0, 0);
        return new Viewbox { Child = c, Height = 124 };
    }

    private static FrameworkElement Desktop()
    {
        var c = new Canvas { Width = 180, Height = 146 };
        Put(c, new ShapePath { Data = Geometry.Parse("M72,116 H108 L112,138 H68 Z"), Fill = Metal(0xFF9EA1A7, 0xFFD5D7DB) }, 0, 0);
        Put(c, new Border { Width = 66, Height = 4, CornerRadius = new CornerRadius(2), Background = Metal(0xFFE4E5E8, 0xFF9A9DA3) }, 57, 137);
        Put(c, new Border { Width = 176, Height = 118, CornerRadius = new CornerRadius(8), Background = Metal(0xFFE9EAEC, 0xFFC3C6CB) }, 2, 0);
        Put(c, new Border { Width = 176, Height = 97, CornerRadius = new CornerRadius(8, 8, 0, 0), Background = Theme.B(0xFF0B0B0D) }, 2, 0);
        Put(c, new Border { Width = 166, Height = 87, CornerRadius = new CornerRadius(3), Background = Screen }, 7, 5);
        Put(c, new ShapePath { Data = Theme.AppleLogo, Fill = Theme.B(0xFF55585E), Width = 10, Height = 12, Stretch = Stretch.Uniform }, 85, 101);
        return new Viewbox { Child = c, Height = 140 };
    }

    private static void Put(Canvas c, UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }
}
