using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassShell.Services;
using GlassShell.UI;

namespace GlassShell.Modules.FloatingDock;

/// <summary>
/// Dock'taki ˄ okuna basınca açılan cam panel: uygulamaların tepsi simgeleri (Discord, Steam...).
/// Sol tık / sağ tık uygulamaya iletilir; uygulama kendi penceresini veya menüsünü açar.
/// Windows'un görev çubuğu hiç gösterilmez.
/// </summary>
public sealed class TrayFlyout : GlassWindow
{
    private const int Columns = 6;
    private const double Cell = 40;

    private readonly TrayIconsService _tray;
    private readonly WrapPanel _icons;
    private readonly TextBlock _empty;
    private Rect _anchorPx;
    private bool _closing;

    public TrayFlyout(TrayIconsService tray)
    {
        NoActivate = false; // dışarı tıklanınca kapanabilmesi için etkinleşmeli
        _tray = tray;
        Title = "GlassShell Tepsi";
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;

        var shell = new Border
        {
            Padding = new Thickness(8),
            BorderThickness = new Thickness(Layered ? 1 : 0),
            CornerRadius = new CornerRadius(ShellRadius(14)),
        };
        shell.SetResourceReference(Border.BackgroundProperty, "Glass.Surface");
        shell.SetResourceReference(Border.BorderBrushProperty, "Glass.Stroke");

        var stack = new StackPanel();
        _icons = new WrapPanel { MaxWidth = Columns * Cell };
        _empty = Ui.Text("Tepside simge yok", 12.5, null, "Glass.FgDim");
        _empty.Margin = new Thickness(8, 6, 8, 6);
        stack.Children.Add(_icons);
        stack.Children.Add(_empty);
        shell.Child = stack;
        Content = shell;

        _tray.Changed += Rebuild;
        Deactivated += (_, _) => SafeClose();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) SafeClose(); };
        SizeChanged += (_, _) => Place();
        Closed += (_, _) => _tray.Changed -= Rebuild;
        Rebuild();
    }

    /// <summary>anchorPx: panelin açıldığı düğmenin ekran dikdörtgeni (fiziksel piksel).</summary>
    public void ShowAbove(Rect anchorPx)
    {
        _anchorPx = anchorPx;
        Show();
        Place();
        Activate();
    }

    private void Place()
    {
        if (Handle == IntPtr.Zero) return;
        Interop.Native.GetWindowRect(Handle, out var r);
        int gap = (int)Math.Round(10 * DpiScale);
        int x = (int)(_anchorPx.Left + _anchorPx.Width / 2 - r.Width / 2.0);
        int y = (int)_anchorPx.Top - gap - r.Height;
        // Ekran dışına taşmasın
        var mon = Core.Monitors.GetAll();
        foreach (var m in mon)
        {
            if (_anchorPx.Left >= m.Bounds.Left && _anchorPx.Left < m.Bounds.Right)
            {
                x = Math.Clamp(x, m.Bounds.Left + gap, m.Bounds.Right - gap - r.Width);
                break;
            }
        }
        SetBoundsPx(x, y, r.Width, r.Height);
    }

    private void Rebuild()
    {
        _icons.Children.Clear();
        var list = _tray.Icons;
        foreach (var icon in list)
        {
            var img = new Image { Source = icon.Icon, Width = 20, Height = 20, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var b = new Button
            {
                Style = Ui.Style("DockItem"),
                Width = Cell,
                Height = Cell,
                Content = img,
                ToolTip = string.IsNullOrWhiteSpace(icon.Title) ? null : icon.Title,
            };
            System.Windows.Automation.AutomationProperties.SetName(b, icon.Title ?? "");
            var captured = icon;
            b.PreviewMouseUp += (_, e) =>
            {
                if (e.ChangedButton is not (MouseButton.Left or MouseButton.Right or MouseButton.Middle)) return;
                e.Handled = true;
                // Önce tıklamayı ilet (panel öndeyken uygulamaya öne gelme izni verilebilir), sonra kapan
                TrayIconsService.Click(captured, e.ChangedButton);
                SafeClose();
            };
            _icons.Children.Add(b);
        }
        _empty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _icons.Visibility = list.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SafeClose()
    {
        if (_closing) return;
        _closing = true;
        Dispatcher.BeginInvoke(Close);
    }
}
