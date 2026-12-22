using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using ShapePath = System.Windows.Shapes.Path;

namespace MacMode.UI;

/// <summary>24 birimlik ızgarada çizilmiş durum simgeleri.</summary>
internal static class Glyph
{
    private sealed record Part(string Data, bool Fill, double Width = 1.8, double Opacity = 1);

    private static readonly Dictionary<string, Part[]> Parts = new()
    {
        ["search"] = [new("M10.5,4 A6.5,6.5 0 1 1 10.49,4 M15.4,15.4 L20.5,20.5", false, 2.1)],
        ["bluetooth"] = [new("M7,8 L17,16 L12,20.5 L12,3.5 L17,8 L7,16", false, 1.7)],
        ["control"] =
        [
            new("M8,4 H16 A4,4 0 0 1 16,12 H8 A4,4 0 0 1 8,4 Z M8,5.7 A2.3,2.3 0 0 0 8,10.3 H16 A2.3,2.3 0 0 0 16,5.7 Z M16,6.2 A1.8,1.8 0 1 1 15.99,6.2 Z", true),
            new("M8,13.4 H16 A4,4 0 0 1 16,21.4 H8 A4,4 0 0 1 8,13.4 Z M8,15.6 A1.8,1.8 0 1 0 8.01,15.6 Z", true),
        ],
        ["sun"] = [new("M12,8 A4,4 0 1 1 11.99,8 Z", true), new("M12,3 V4.6 M12,19.4 V21 M3,12 H4.6 M19.4,12 H21 M5.6,5.6 L6.8,6.8 M17.2,17.2 L18.4,18.4 M18.4,5.6 L17.2,6.8 M6.8,17.2 L5.6,18.4", false, 1.9)],
        ["speaker"] = [new("M4,9.5 H7.5 L12,5.5 V18.5 L7.5,14.5 H4 Z", true), new("M14.8,9.2 A4,4 0 0 1 14.8,14.8 M17.3,6.8 A7.4,7.4 0 0 1 17.3,17.2", false, 1.7)],
        ["mute"] = [new("M4,9.5 H7.5 L12,5.5 V18.5 L7.5,14.5 H4 Z", true), new("M15.5,9.5 L20.5,14.5 M20.5,9.5 L15.5,14.5", false, 1.8)],
        ["moon"] = [new("M19.5,14.2 A8,8 0 1 1 9.8,4.5 A6.4,6.4 0 0 0 19.5,14.2 Z", true)],
        ["camera"] = [new("M4,8 V5.5 A1.5,1.5 0 0 1 5.5,4 H8 M16,4 H18.5 A1.5,1.5 0 0 1 20,5.5 V8 M20,16 V18.5 A1.5,1.5 0 0 1 18.5,20 H16 M8,20 H5.5 A1.5,1.5 0 0 1 4,18.5 V16", false), new("M12,8.6 A3.4,3.4 0 1 1 11.99,8.6 Z", true)],
        ["lock"] = [new("M6.5,10.5 H17.5 A1.5,1.5 0 0 1 19,12 V19 A1.5,1.5 0 0 1 17.5,20.5 H6.5 A1.5,1.5 0 0 1 5,19 V12 A1.5,1.5 0 0 1 6.5,10.5 Z", true), new("M8,10.5 V7.5 A4,4 0 0 1 16,7.5 V10.5", false, 1.9)],
        ["share"] = [new("M12,14.2 A2.2,2.2 0 1 1 12.01,14.2 Z", true), new("M8.2,15.8 A5.4,5.4 0 1 1 15.8,15.8 M5.4,18.6 A9.4,9.4 0 1 1 18.6,18.6", false, 1.7)],
        ["note"] = [new("M9,18 A2.6,2.6 0 1 1 9,15.6 V5.5 L19,3.8 V15.6 A2.6,2.6 0 1 1 17.4,13.4 V8 L10.6,9.2 V18 Z", true)],
        ["play"] = [new("M7,4.5 L19.5,12 L7,19.5 Z", true)],
        ["pause"] = [new("M6.5,5 H10 V19 H6.5 Z M14,5 H17.5 V19 H14 Z", true)],
        ["next"] = [new("M4,6 L12,12 L4,18 Z M12,6 L20,12 L12,18 Z", true)],
        ["prev"] = [new("M20,6 L12,12 L20,18 Z M12,6 L4,12 L12,18 Z", true)],
        ["siri"] = [new("M12,3.6 A8.4,8.4 0 1 1 11.99,3.6 Z", false, 1.7), new("M3.8,12.9 C6.6,9.6 9.4,10.2 12,12.2 S17.6,14.8 20.2,11.3", false, 1.7)],
        ["mic"] = [new("M12,3.5 A2.9,2.9 0 0 1 14.9,6.4 V11.6 A2.9,2.9 0 0 1 9.1,11.6 V6.4 A2.9,2.9 0 0 1 12,3.5 Z", true), new("M6.3,11.2 A5.7,5.7 0 0 0 17.7,11.2 M12,17 V20.4 M9,20.4 H15", false, 1.7)],
        ["plus"] = [new("M12,5 V19 M5,12 H19", false, 1.9)],
        ["close"] = [new("M6.2,6.2 L17.8,17.8 M17.8,6.2 L6.2,17.8", false, 2)],
        ["expand"] = [new("M14,4.5 H19.5 V10 M19.5,4.5 L13.4,10.6 M10,19.5 H4.5 V14 M4.5,19.5 L10.6,13.4", false, 1.9)],
        ["up"] = [new("M12,19.5 V5 M5.8,11.2 L12,5 L18.2,11.2", false, 2.4)],
        ["pin"] = [new("M9,3.8 H15 L14.3,10 L17.4,13.2 H6.6 L9.7,10 Z", true), new("M12,13.2 V20.6", false, 1.7)],
        ["bin"] = [new("M4.5,6.6 H19.5 M9,6.4 V4.2 H15 V6.4 M6.4,6.8 L7.4,19.8 H16.6 L17.6,6.8 M10.2,10 V16.6 M13.8,10 V16.6", false, 1.6)],
        ["eye"] = [new("M4,8.4 V6 A2,2 0 0 1 6,4 H8.4 M15.6,4 H18 A2,2 0 0 1 20,6 V8.4 M20,15.6 V18 A2,2 0 0 1 18,20 H15.6 M8.4,20 H6 A2,2 0 0 1 4,18 V15.6", false, 1.8), new("M12,8.2 L13,11 L15.8,12 L13,13 L12,15.8 L11,13 L8.2,12 L11,11 Z", true)],
        ["text"] = [new("M5,7.6 V5 H19 V7.6 M12,5 V19 M9,19 H15", false, 1.9)],
        ["copy"] = [new("M9,8.4 H18 A1.4,1.4 0 0 1 19.4,9.8 V18.6 A1.4,1.4 0 0 1 18,20 H9 A1.4,1.4 0 0 1 7.6,18.6 V9.8 A1.4,1.4 0 0 1 9,8.4 Z M4.6,15.2 V5.4 A1.4,1.4 0 0 1 6,4 H14.6", false, 1.7)],
        ["save"] = [new("M12,4 V14.6 M7.4,10.2 L12,14.8 L16.6,10.2 M4.6,16.4 V19 A1.2,1.2 0 0 0 5.8,20.2 H18.2 A1.2,1.2 0 0 0 19.4,19 V16.4", false, 1.8)],
        ["paint"] = [new("M12,3.6 C15.4,7.8 17.8,10.6 17.8,14.2 A5.8,5.8 0 0 1 6.2,14.2 C6.2,10.6 8.6,7.8 12,3.6 Z", false, 1.7), new("M12,8 C14,10.4 15.4,12.3 15.4,14.3 A3.4,3.4 0 0 1 12,17.7 Z", true)],
        ["keyboard"] = [new("M4.6,6.4 H19.4 A1.6,1.6 0 0 1 21,8 V16 A1.6,1.6 0 0 1 19.4,17.6 H4.6 A1.6,1.6 0 0 1 3,16 V8 A1.6,1.6 0 0 1 4.6,6.4 Z M6.6,10 H6.7 M10.2,10 H10.3 M13.8,10 H13.9 M17.3,10 H17.4 M8,14 H16", false, 1.7)],
        ["gear"] = [new("M12,8.6 A3.4,3.4 0 1 1 11.99,8.6 M12,3.2 V6 M12,18 V20.8 M3.2,12 H6 M18,12 H20.8 M5.8,5.8 L7.8,7.8 M16.2,16.2 L18.2,18.2 M18.2,5.8 L16.2,7.8 M7.8,16.2 L5.8,18.2", false, 2.1)],
        ["menubar"] = [new("M4.8,5 H19.2 A1.6,1.6 0 0 1 20.8,6.6 V17.4 A1.6,1.6 0 0 1 19.2,19 H4.8 A1.6,1.6 0 0 1 3.2,17.4 V6.6 A1.6,1.6 0 0 1 4.8,5 Z", false, 1.6), new("M4,5.8 H20 V9 H4 Z", true)],
        ["dock"] = [new("M4.8,5 H19.2 A1.6,1.6 0 0 1 20.8,6.6 V17.4 A1.6,1.6 0 0 1 19.2,19 H4.8 A1.6,1.6 0 0 1 3.2,17.4 V6.6 A1.6,1.6 0 0 1 4.8,5 Z", false, 1.6), new("M7,14 H17 V16.8 H7 Z", true)],
        ["check"] = [new("M5,12.5 L10,17.5 L19,6.5", false, 2.4)],
        ["ethernet"] = [new("M12,3.5 V20.5 M7,8.5 L3.5,12 L7,15.5 M17,8.5 L20.5,12 L17,15.5 M7.5,12 H7.6 M16.4,12 H16.5", false, 1.8)],
        ["globe"] = [new("M12,3.5 A8.5,8.5 0 1 1 11.99,3.5 M3.5,12 H20.5 M12,3.5 C6.6,8.5 6.6,15.5 12,20.5 C17.4,15.5 17.4,8.5 12,3.5", false, 1.5)],
        ["window"] = [new("M5,5 H19 A1.6,1.6 0 0 1 20.6,6.6 V17.4 A1.6,1.6 0 0 1 19,19 H5 A1.6,1.6 0 0 1 3.4,17.4 V6.6 A1.6,1.6 0 0 1 5,5 M3.4,9 H20.6", false, 1.6)],
    };

    public static FrameworkElement Make(string name, double size, Brush brush) => Build(Parts[name], size, brush);

    public static FrameworkElement Wifi(double size, Brush brush, int bars, bool on)
    {
        // Yelpaze: içten dışa üç dilim; zayıf sinyalde dış dilimler soluk
        double O(int need) => !on ? .3 : bars >= need ? 1 : .32;
        List<Part> p =
        [
            new("M12,19.6 L9.2,16.4 A4.2,4.2 0 0 1 14.8,16.4 Z", true, Opacity: O(1)),
            new("M7.1,14 A7.2,7.2 0 0 1 16.9,14", false, 2.5, O(2)),
            new("M3.7,10.2 A12,12 0 0 1 20.3,10.2", false, 2.5, O(3)),
        ];
        if (!on) p.Add(new("M4.5,4 L19.5,20.5", false, 1.8));
        return Build(p, size, brush);
    }

    public static FrameworkElement Battery(double percent, bool charging, Brush brush, bool number)
    {
        var fill = percent <= 20 && !charging ? Theme.B(0xFFFF3B30) : charging ? Theme.B(0xFF34C759) : brush;
        var c = new Canvas { Width = 28, Height = 13, VerticalAlignment = VerticalAlignment.Center };
        // Dolu hap: boş kısım yarı saydam, dolu kısım düz renk
        c.Children.Add(new Border { Width = 25, Height = 13, CornerRadius = new CornerRadius(4.4), Background = brush, Opacity = .38 });
        c.Children.Add(new Border { Width = 25, Height = 13, CornerRadius = new CornerRadius(4.4), Background = fill, Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(3, 25 * percent / 100), 13)) });
        c.Children.Add(new ShapePath { Data = Geometry.Parse("M26,4.3 A2.4,2.4 0 0 1 26,8.7 Z"), Fill = brush, Opacity = percent >= 99 ? 1 : .45 });
        if (number)
        {
            var light = brush is SolidColorBrush { Color.R: > 128 } && fill == brush;
            var t = new TextBlock { Text = percent.ToString("0"), FontSize = percent >= 100 ? 8.5 : 10, FontWeight = FontWeights.Bold, Foreground = light ? Theme.B(0xE6000000) : Theme.White, Width = 25, TextAlignment = TextAlignment.Center };
            Canvas.SetTop(t, percent >= 100 ? 1.2 : .2);
            c.Children.Add(t);
        }
        else if (charging) c.Children.Add(new ShapePath { Data = Geometry.Parse("M13.6,1 L8.6,7.4 H11.8 L10.6,12 L15.8,5.6 H12.5 Z"), Fill = Theme.White });
        return c;
    }

    private static Viewbox Build(IEnumerable<Part> parts, double size, Brush brush)
    {
        var c = new Canvas { Width = 24, Height = 24 };
        foreach (var p in parts)
            c.Children.Add(new ShapePath
            {
                Data = Geometry.Parse(p.Data), Opacity = p.Opacity, Fill = p.Fill ? brush : null, Stroke = p.Fill ? null : brush, StrokeThickness = p.Width,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            });
        return new Viewbox { Width = size, Height = size, Child = c, VerticalAlignment = VerticalAlignment.Center };
    }
}

/// <summary>Ekran okuyucuların (ve doğrulama betiğinin) adıyla bulabildiği tıklanabilir yüzeyler.</summary>
internal sealed class HitBorder : Border
{
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new HitPeer(this);
}

internal sealed class HitCanvas : Canvas
{
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new HitPeer(this);
}

internal sealed class HitPeer(FrameworkElement e) : System.Windows.Automation.Peers.FrameworkElementAutomationPeer(e)
{
    protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => System.Windows.Automation.Peers.AutomationControlType.Button;
    protected override bool IsControlElementCore() => true;
    protected override bool IsContentElementCore() => true;
}

internal static class Ui
{
    public static TextBlock Text(string s, double size, Brush brush, FontWeight? weight = null) => new()
    {
        Text = s, FontSize = size, Foreground = brush, FontWeight = weight ?? FontWeights.Normal,
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    /// <summary>Bulanık arka plan + renk katmanı + ince parlak kenar + gölge.</summary>
    public static Grid GlassPanel(ImageSource? behind, double radius, UIElement child, double shadow = 24)
    {
        var r = new CornerRadius(radius);
        return new Grid
        {
            Children =
            {
                new Border { CornerRadius = r, Background = Theme.PanelSolid, Effect = new DropShadowEffect { BlurRadius = shadow, ShadowDepth = shadow / 4, Direction = 270, Opacity = .34 } },
                new Border { CornerRadius = r, Background = behind == null ? Theme.PanelSolid : new ImageBrush(behind) { Stretch = Stretch.Fill } },
                Lens(behind, radius),
                new Border { CornerRadius = r, Background = behind == null ? null : Theme.PanelTint, BorderThickness = new Thickness(.8), BorderBrush = Theme.Hairline },
                new Border { CornerRadius = new CornerRadius(Math.Max(0, radius - .8)), Margin = new Thickness(.8), BorderThickness = new Thickness(1), BorderBrush = Theme.Specular },
                child,
            },
        };
    }

    /// <summary>Camın kenarındaki kırılma: arkadaki görüntü kenar boyunca büyütülüp ters yöne kaydırılır.</summary>
    public static Border Lens(ImageSource? behind, double radius)
    {
        var b = new Border { CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(Math.Min(7, radius * .5)), Opacity = .8, IsHitTestVisible = false };
        if (behind != null) b.BorderBrush = new ImageBrush(behind) { Stretch = Stretch.Fill, RelativeTransform = new ScaleTransform(-1.05, -1.05, .5, .5), TileMode = TileMode.FlipXY };
        return b;
    }

    /// <summary>Yuvarlak cam düğme (araç çubukları, Siri paneli).</summary>
    public static Border Round(string glyph, double size, Brush ink, Brush back, Action click, string name)
    {
        var icon = Glyph.Make(glyph, size * .5, ink);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var b = new HitBorder { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = back, BorderBrush = Theme.Specular, BorderThickness = new Thickness(.8), Child = icon };
        b.MouseEnter += (_, _) => b.Opacity = .82;
        b.MouseLeave += (_, _) => b.Opacity = 1;
        b.MouseLeftButtonDown += (_, e) => { b.Opacity = .6; e.Handled = true; };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        OnClick(b, () => { b.Opacity = 1; click(); });
        return b;
    }

    /// <summary>macOS düğmesi.</summary>
    public static Border Button(string text, Action click, bool primary = false, double minWidth = 84)
    {
        var normal = primary ? Theme.Accent : Theme.Dark ? Theme.B(0x30FFFFFF) : Theme.B(0xFFFFFFFF);
        var hover = primary ? Theme.B(0xFF2B8CFF) : Theme.Dark ? Theme.B(0x46FFFFFF) : Theme.B(0xFFECECEE);
        var b = new HitBorder
        {
            CornerRadius = new CornerRadius(14), Background = normal, MinWidth = minWidth, Height = 28, Padding = new Thickness(14, 0, 14, 0),
            BorderThickness = new Thickness(primary ? 0 : .8), BorderBrush = Theme.Hairline, SnapsToDevicePixels = true,
            Child = new TextBlock { Text = text, Foreground = primary ? Theme.White : Theme.Text, FontSize = 13, FontWeight = FontWeights.Medium, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        b.MouseEnter += (_, _) => b.Background = hover;
        b.MouseLeave += (_, _) => { b.Background = normal; b.Opacity = 1; };
        b.MouseLeftButtonDown += (_, e) => { b.Opacity = .75; e.Handled = true; };
        b.MouseLeftButtonUp += (_, e) => { b.Opacity = 1; e.Handled = true; click(); };
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        return b;
    }

    public static void OnClick(UIElement e, Action a) => e.MouseLeftButtonUp += (_, ev) => { ev.Handled = true; a(); };

    /// <summary>Düğme renkleri ve 12 birimlik kutudaki simgeleri.</summary>
    public static readonly (uint Fill, uint Edge, uint Ink, string Glyph, bool Filled, string Name)[] Lights =
    [
        (0xFFFF5F57, 0xFFE0443E, 0xFF4D0000, "M3.7,3.7 L8.3,8.3 M8.3,3.7 L3.7,8.3", false, "Kapat"),
        (0xFFFEBC2E, 0xFFDEA123, 0xFF985600, "M3,6 L9,6", false, "Küçült"),
        (0xFF28C840, 0xFF1AAB29, 0xFF006500, "M3.4,8.8 V4.6 L7.6,8.8 Z M8.6,3.4 V7.6 L4.4,3.4 Z", true, "Tam ekran"),
    ];

    /// <summary>Kırmızı-sarı-yeşil düğmeler; üzerine gelince simgeleri görünür.</summary>
    public static StackPanel TrafficLights(Action? close, Action? minimize, Action? zoom, double size = 14, double gap = 9)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
        var symbols = new List<ShapePath>();
        void Add(uint fill, uint edge, uint ink, string glyph, bool filled, Action? act, string name)
        {
            var sym = new ShapePath
            {
                Data = Geometry.Parse(glyph), Stroke = filled ? null : Theme.B(ink), Fill = filled ? Theme.B(ink) : null, StrokeThickness = 1.4, Opacity = 0,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            };
            if (act != null) symbols.Add(sym);
            var dot = new Grid
            {
                Width = 12, Height = 12, Background = Brushes.Transparent,
                Children =
                {
                    new Border { CornerRadius = new CornerRadius(6), Background = act == null ? Theme.B(Theme.Dark ? 0xFF56565B : 0xFFC8C8CB) : Theme.B(fill), BorderBrush = act == null ? Theme.B(0x22000000) : Theme.B(edge), BorderThickness = new Thickness(.6) },
                    sym,
                },
            };
            var v = new Viewbox { Width = size, Height = size, Child = dot, Margin = new Thickness(panel.Children.Count == 0 ? 0 : gap, 0, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(v, name);
            if (act != null)
            {
                v.MouseLeftButtonDown += (_, e) => { v.Opacity = .7; e.Handled = true; };
                v.MouseLeave += (_, _) => v.Opacity = 1;
                v.MouseLeftButtonUp += (_, e) => { v.Opacity = 1; e.Handled = true; act(); };
            }
            panel.Children.Add(v);
        }
        var acts = new[] { close, minimize, zoom };
        for (var i = 0; i < 3; i++) { var l = Lights[i]; Add(l.Fill, l.Edge, l.Ink, l.Glyph, l.Filled, acts[i], l.Name); }
        panel.MouseEnter += (_, _) => symbols.ForEach(s => s.Opacity = 1);
        panel.MouseLeave += (_, _) => symbols.ForEach(s => s.Opacity = 0);
        return panel;
    }

    /// <summary>İnce, oksuz macOS kaydırma çubuğu.</summary>
    public static ScrollViewer Scroller(UIElement? content = null)
    {
        var v = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        v.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), ScrollStyle ??= (Style)System.Windows.Markup.XamlReader.Parse("""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
              <Setter Property="MinWidth" Value="0"/><Setter Property="Width" Value="10"/>
              <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar">
                <Grid Background="Transparent"><Track x:Name="PART_Track" IsDirectionReversed="True"><Track.Thumb><Thumb MinHeight="30"><Thumb.Template><ControlTemplate TargetType="Thumb">
                  <Grid Background="Transparent"><Border CornerRadius="3" Margin="1,2,3,2" Background="#80808080"/></Grid>
                </ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid>
              </ControlTemplate></Setter.Value></Setter>
            </Style>
            """));
        return v;
    }
    private static Style? ScrollStyle;

    /// <summary>macOS anahtarı.</summary>
    public static Border Toggle(bool on, Action<bool> changed)
    {
        var knob = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Theme.White, HorizontalAlignment = HorizontalAlignment.Left, Effect = new DropShadowEffect { BlurRadius = 3, ShadowDepth = 1, Direction = 270, Opacity = .3 } };
        var b = new Border { Width = 38, Height = 22, CornerRadius = new CornerRadius(11), Child = knob, HorizontalAlignment = HorizontalAlignment.Right };
        void Paint(double x) { b.Background = on ? Theme.Accent : Theme.Dark ? Theme.B(0x3CFFFFFF) : Theme.B(0x2A000000); knob.Margin = new Thickness(x, 0, 0, 0); }
        Paint(on ? 18 : 2);
        OnClick(b, () =>
        {
            on = !on;
            Frames.Run(140, t => Paint(2 + 16 * (on ? Frames.EaseOut(t) : 1 - Frames.EaseOut(t))));
            changed(on);
        });
        return b;
    }
}

/// <summary>Kontrol Merkezi sürgüsü: solunda simge olan kalın iz.</summary>
internal sealed class MacSlider : Grid
{
    private readonly Border _fill, _knob;
    private readonly FrameworkElement _icon;
    private readonly double _min;
    private double _value;

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new HitPeer(this);

    public event Action<double>? Changed;
    public event Action? Released;
    public bool Dragging => IsMouseCaptured;

    /// <param name="accent">Vurgu renkli dolgu (açık renkli pencere zemininde beyaz görünmez)</param>
    public MacSlider(string glyph, double height = 24, bool accent = false)
    {
        Height = height;
        _min = height;
        Background = Brushes.Transparent;
        var r = new CornerRadius(height / 2);
        _fill = new Border { CornerRadius = r, Background = accent ? Theme.Accent : Theme.White, HorizontalAlignment = HorizontalAlignment.Left };
        _knob = new Border
        {
            Width = height, Height = height, CornerRadius = r, Background = Theme.White, HorizontalAlignment = HorizontalAlignment.Left,
            BorderBrush = Theme.B(0x1E000000), BorderThickness = new Thickness(.8), Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = .5, Opacity = .28 },
        };
        _icon = Glyph.Make(glyph, height * .66, accent ? Theme.White : Theme.B(0x99000000));
        _icon.HorizontalAlignment = HorizontalAlignment.Left;
        _icon.Margin = new Thickness(height * .2, 0, 0, 0);
        _icon.IsHitTestVisible = false;
        Children.Add(new Border { CornerRadius = r, Background = Theme.Dark ? Theme.B(0x30FFFFFF) : Theme.B(0x1F000000), BorderBrush = Theme.B(0x14000000), BorderThickness = new Thickness(.8) });
        Children.Add(_fill);
        Children.Add(_knob);
        Children.Add(_icon);
        SizeChanged += (_, _) => Arrange();
        MouseLeftButtonDown += (_, e) => { CaptureMouse(); FromMouse(e); e.Handled = true; };
        MouseMove += (_, e) => { if (IsMouseCaptured) FromMouse(e); };
        MouseLeftButtonUp += (_, e) => { if (!IsMouseCaptured) return; ReleaseMouseCapture(); Released?.Invoke(); e.Handled = true; };
        MouseWheel += (_, e) => { Value = _value + Math.Sign(e.Delta) * .04; Changed?.Invoke(_value); e.Handled = true; };
    }

    public double Value { get => _value; set { _value = Math.Clamp(value, 0, 1); Arrange(); } }

    private void FromMouse(MouseEventArgs e)
    {
        Value = (e.GetPosition(this).X - _min / 2) / Math.Max(1, ActualWidth - _min);
        Changed?.Invoke(_value);
    }

    private void Arrange()
    {
        var x = Math.Max(0, ActualWidth - _min) * _value;
        _knob.Margin = new Thickness(x, 0, 0, 0);
        _fill.Width = x + _min;
        _fill.Opacity = _value < .01 ? 0 : 1; // sıfırda düğmenin çevresinde halka kalmasın
    }
}
