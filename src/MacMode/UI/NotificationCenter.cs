using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>Saate tıklayınca sağdan kayan araç takımları: takvim, saat, pil, çalan parça.</summary>
internal sealed class NotificationCenter : Popover
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private const double Wide = 330, Gap = 12;
    private readonly Engine _engine;

    protected override Motion Entrance => Motion.SlideLeft;

    private NotificationCenter(Engine engine) : base(22) => _engine = engine;

    public static async void Toggle(MonitorInfo m, Engine engine, object owner)
    {
        if (Current is NotificationCenter) { CloseCurrent(); return; }
        Theme.Refresh(engine.Settings.Appearance);
        var media = await engine.Status.ReadMediaAsync();
        var c = new NotificationCenter(engine);
        c.Open(m, owner, c.Build(media), m.Bounds.Right - m.Px(8), m.Bounds.Top + m.Px(MenuBarWindow.BarHeight + 8), alignRight: true);
    }

    private static Border Card(UIElement child) => new()
    {
        CornerRadius = new CornerRadius(18), Background = Theme.Dark ? Theme.B(0x2EFFFFFF) : Theme.B(0xB3FFFFFF), BorderBrush = Theme.B(0x14FFFFFF), BorderThickness = new Thickness(.8),
        Padding = new Thickness(16, 14, 16, 14), Child = child, Margin = new Thickness(0, 0, 0, Gap),
    };

    private FrameworkElement Build(StatusService.MediaInfo? media)
    {
        var now = DateTime.Now;
        var root = new StackPanel { Width = Wide, Margin = new Thickness(14, 14, 14, 14 - Gap / 2) };

        var date = Ui.Text(now.ToString("dddd", Tr).ToUpper(Tr), 12, Theme.B(0xFFFF453A), FontWeights.Bold);
        var day = Ui.Text(now.ToString("d MMMM", Tr), 27, Theme.Text, FontWeights.SemiBold);
        var face = Clock(now);
        var head = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, Children = { new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { date, day } }, face } };
        Grid.SetColumn(face, 1);
        root.Children.Add(Card(head));
        root.Children.Add(Card(Month(now)));

        var s = _engine.Status;
        if (s.Battery is { } b)
        {
            var ring = Ring(b / 100.0, b <= 20 && !s.Charging ? 0xFFFF453A : 0xFF30D158, 46);
            var text = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text($"%{b}", 20, Theme.Text, FontWeights.SemiBold), Ui.Text(s.Charging ? "Güç adaptörüne bağlı" : "Pilden çalışıyor", 12, Theme.SubText) } };
            root.Children.Add(Card(new StackPanel { Orientation = Orientation.Horizontal, Children = { ring, text } }));
        }
        root.Children.Add(Card(ControlCenter.Media(media)));
        var native = Ui.Button("Bildirimleri Göster", () => { CloseCurrent(); Native.SendKeys(0x5B, 'N'); });
        native.Height = 32;
        native.CornerRadius = new CornerRadius(10);
        native.Margin = new Thickness(0, 0, 0, Gap / 2);
        root.Children.Add(native);
        return root;
    }

    private static Grid Month(DateTime now)
    {
        var g = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        for (var c = 0; c < 7; c++) g.ColumnDefinitions.Add(new ColumnDefinition());
        void Put(UIElement e, int row, int col)
        {
            while (g.RowDefinitions.Count <= row) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(g.RowDefinitions.Count == 0 ? 24 : 29) });
            Grid.SetRow(e, row);
            Grid.SetColumn(e, col);
            g.Children.Add(e);
        }
        var title = Ui.Text(now.ToString("MMMM yyyy", Tr).ToUpper(Tr), 11.5, Theme.B(0xFFFF453A), FontWeights.Bold);
        Grid.SetColumnSpan(title, 7);
        Put(title, 0, 0);
        TextBlock Centered(string t, Brush b, FontWeight w) { var x = Ui.Text(t, 12, b, w); x.HorizontalAlignment = HorizontalAlignment.Center; return x; }
        for (var i = 0; i < 7; i++) Put(Centered("PSÇPCCP"[i].ToString(), Theme.SubText, FontWeights.SemiBold), 1, i);
        var first = new DateTime(now.Year, now.Month, 1);
        var offset = ((int)first.DayOfWeek + 6) % 7; // hafta pazartesi başlar
        for (var d = 1; d <= DateTime.DaysInMonth(now.Year, now.Month); d++)
        {
            var at = offset + d - 1;
            var today = d == now.Day;
            var text = Centered(d.ToString(), today ? Theme.White : at % 7 >= 5 ? Theme.SubText : Theme.Text, today ? FontWeights.Bold : FontWeights.Medium);
            text.VerticalAlignment = VerticalAlignment.Center;
            Put(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = today ? Theme.B(0xFFFF453A) : null, Child = text }, 2 + at / 7, at % 7);
        }
        return g;
    }

    private static Viewbox Clock(DateTime now)
    {
        var c = new Canvas { Width = 100, Height = 100 };
        c.Children.Add(new Ellipse { Width = 100, Height = 100, Fill = Theme.Dark ? Theme.B(0xFFF5F5F7) : Theme.B(0xFF1D1D1F) });
        var ink = Theme.Dark ? Theme.B(0xFF1D1D1F) : Theme.White;
        void Hand(double angle, double from, double to, double width, Brush b)
        {
            var a = angle * Math.PI / 180;
            c.Children.Add(new Line { X1 = 50 + from * Math.Sin(a), Y1 = 50 - from * Math.Cos(a), X2 = 50 + to * Math.Sin(a), Y2 = 50 - to * Math.Cos(a), StrokeThickness = width, Stroke = b, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        }
        for (var i = 0; i < 12; i++) Hand(i * 30, i % 3 == 0 ? 37 : 40, 43, i % 3 == 0 ? 3 : 2, ink);
        Hand((now.Hour % 12 + now.Minute / 60.0) * 30, 0, 23, 5, ink);
        Hand(now.Minute * 6, 0, 35, 3.6, ink);
        c.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = Theme.B(0xFFFF9F0A), Margin = new Thickness(46.5, 46.5, 0, 0) });
        return new Viewbox { Width = 76, Height = 76, Child = c };
    }

    private static Grid Ring(double value, uint color, double size)
    {
        value = Math.Clamp(value, .01, .999);
        double r = size / 2 - 3, a = value * 2 * Math.PI, m = size / 2;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(m, m - r), false, false);
            c.ArcTo(new Point(m + r * Math.Sin(a), m - r * Math.Cos(a)), new Size(r, r), 0, value > .5, SweepDirection.Clockwise, true, false);
        }
        return new Grid
        {
            Width = size, Height = size,
            Children =
            {
                new Ellipse { Width = 2 * r + 5, Height = 2 * r + 5, StrokeThickness = 5, Stroke = Theme.Dark ? Theme.B(0x26FFFFFF) : Theme.B(0x1A000000) },
                new System.Windows.Shapes.Path { Data = g, Stroke = Theme.B(color), StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round },
            },
        };
    }
}
