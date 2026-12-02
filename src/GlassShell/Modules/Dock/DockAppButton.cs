using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using GlassShell.Services;
using GlassShell.UI;

namespace GlassShell.Modules.FloatingDock;

/// <summary>Dock'taki bir uygulama: sabitlenmiş, çalışan veya ikisi birden.</summary>
public sealed class DockApp
{
    /// <summary>Gruplama anahtarı (küçük harf exe yolu veya .lnk yolu).</summary>
    public required string Key { get; init; }
    /// <summary>Sabitlenmişse .lnk/.exe yolu.</summary>
    public string? PinPath { get; init; }
    /// <summary>Çalışan veya kısayolun hedefi olan exe.</summary>
    public string? ExePath { get; set; }
    public required string Name { get; set; }
    /// <summary>Sola sabit (Dosya Gezgini); kaldırılamaz.</summary>
    public bool Fixed { get; init; }
    public List<IntPtr> Windows { get; } = new();

    public bool IsPinned => PinPath is not null;
    public bool IsRunning => Windows.Count > 0;
    public string? LaunchPath => PinPath ?? ExePath;
}

/// <summary>
/// Dock uygulama simgesi: üzerine gelince hafifçe büyür, altında açık/aktif göstergesi.
/// Büyüme animasyonu ~140 ms sürer ve biter; boşta hiç kare çizmez.
/// </summary>
public sealed class DockAppButton : Button
{
    private readonly Image _image;
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly Rectangle _indicator;
    private readonly Border _iconHost;
    private bool _magnify;

    public DockApp App { get; private set; }

    public DockAppButton(DockApp app, double iconSize, double itemHeight, bool magnify)
    {
        App = app;
        _magnify = magnify;
        Style = Ui.Style("DockItem");
        ToolTip = app.Name;
        System.Windows.Automation.AutomationProperties.SetName(this, app.Name);

        _image = new Image
        {
            Width = iconSize,
            Height = iconSize,
            Stretch = Stretch.Uniform,
        };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);

        _iconHost = new Border
        {
            Child = _image,
            RenderTransform = _scale,
            RenderTransformOrigin = new Point(0.5, 0.6),
        };

        _indicator = new Rectangle
        {
            Height = 3,
            Width = 5,
            RadiusX = 1.5,
            RadiusY = 1.5,
            VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, -1),
            Visibility = Visibility.Collapsed,
        };

        var g = new Grid { Width = iconSize + 14, Height = itemHeight };
        g.Children.Add(_iconHost);
        g.Children.Add(_indicator);
        Content = g;
        Margin = new Thickness(1, 0, 1, 0);

        MouseEnter += (_, _) => Animate(_magnify ? 1.12 : 1.0);
        MouseLeave += (_, _) => Animate(1.0);
        ToolTipOpening += (_, _) => ToolTip = BuildTooltip();
        SetIcon();
    }

    public void Configure(double iconSize, double itemHeight, bool magnify)
    {
        _magnify = magnify;
        _image.Width = _image.Height = iconSize;
        ((Grid)Content).Width = iconSize + 14;
        ((Grid)Content).Height = itemHeight;
    }

    public void SetApp(DockApp app)
    {
        bool iconChanged = app.Key != App.Key || (_image.Source is null && app.IsRunning);
        App = app;
        if (iconChanged) SetIcon();
    }

    private void SetIcon()
    {
        var a = App;
        ImageSource? src = null;
        if (a.PinPath is not null) src = IconCache.ForPath(a.PinPath);
        if (src is null && a.ExePath is not null) src = IconCache.ForPath(a.ExePath);
        if (src is null && a.Windows.Count > 0) src = IconCache.ForWindow(a.Windows[0]);
        _image.Source = src;
    }

    private string BuildTooltip()
    {
        if (App.Windows.Count == 1)
        {
            var title = Interop.ShellNative.GetWindowTitle(App.Windows[0]);
            return string.IsNullOrWhiteSpace(title) || title == App.Name ? App.Name : $"{App.Name}\n{title}";
        }
        return App.Windows.Count > 1 ? $"{App.Name} — {App.Windows.Count} pencere" : App.Name;
    }

    /// <summary>Açık / öne çıkmış / dikkat istiyor göstergesi.</summary>
    public void UpdateState(bool active, bool flashing)
    {
        if (!App.IsRunning)
        {
            _indicator.Visibility = Visibility.Collapsed;
            return;
        }
        _indicator.Visibility = Visibility.Visible;
        _indicator.Width = active ? 16 : (App.Windows.Count > 1 ? 9 : 5);
        if (flashing) _indicator.Fill = FlashBrush;
        else _indicator.SetResourceReference(Shape.FillProperty, active ? "Glass.Accent" : "Glass.FgDim");
    }

    private static readonly Brush FlashBrush = Ui.Brush("#FFB020");

    private void Animate(double to)
    {
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }
}
