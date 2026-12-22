using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>
/// ⌘-Tab karşılığı: Alt+Tab basılıyken uygulamalar yan yana görünür, Alt bırakılınca seçilene geçilir.
/// Hızlı bir Alt+Tab'da pencere hiç görünmeden son uygulamaya geçer.
/// </summary>
internal sealed class AppSwitcher : ShellWindow
{
    private const double Cell = 104, Art = 84, Pad = 30;
    private readonly List<DockItem> _apps;
    private readonly List<Border> _cells = [];
    private readonly TextBlock _name;
    private readonly DispatcherTimer _show = new(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(110) };
    private readonly MonitorInfo _monitor;
    private int _selected;
    private bool _closing;
    public Action? Chosen { get; init; }

    public AppSwitcher(MonitorInfo m, List<DockItem> apps) : base(activatable: false, perPixelAlpha: true)
    {
        (_monitor, _apps) = (m, apps);
        Title = "Uygulama değiştirici";
        Theme.Refresh(Engine.Current.Settings.Appearance);
        _name = Ui.Text("", 13.5, Theme.Text, FontWeights.Medium);
        _show.Tick += (_, _) => { _show.Stop(); Reveal(); };
        _show.Start();
    }

    private void Reveal()
    {
        // Ekrana sığmayan uygulama olursa hücreler küçülür
        var cell = Math.Min(Cell, (_monitor.WidthDip - 120) / Math.Max(1, _apps.Count));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < _apps.Count; i++)
        {
            var n = i;
            var img = new Image { Width = Art * cell / Cell, Height = Art * cell / Cell, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            IconService.Dock(_apps[i], s => img.Source = s);
            var b = new HitBorder { Width = cell, Height = cell, CornerRadius = new CornerRadius(16), Background = Brushes.Transparent, Child = img };
            System.Windows.Automation.AutomationProperties.SetName(b, _apps[i].Name);
            b.MouseMove += (_, _) => Select(n);
            Ui.OnClick(b, () => { Select(n); Chosen?.Invoke(); });
            _cells.Add(b);
            row.Children.Add(b);
        }
        _name.HorizontalAlignment = HorizontalAlignment.Center;
        _name.Margin = new Thickness(0, 6, 0, 0);
        double w = cell * _apps.Count + 36, h = cell + 66;
        int pw = _monitor.Px(w), ph = _monitor.Px(h), pad = _monitor.Px(Pad), x = _monitor.Bounds.Left + (_monitor.Bounds.Width - pw) / 2, y = _monitor.Bounds.Top + (_monitor.Bounds.Height - ph) / 2;
        var panel = Ui.GlassPanel(Glass.Capture(new RECT(x, y, x + pw, y + ph)), 24, new StackPanel { Margin = new Thickness(18), Children = { row, _name } });
        panel.Margin = new Thickness(Pad);
        panel.Opacity = 0;
        Content = panel;
        Place(new RECT(x - pad, y - pad, x + pw + pad, y + ph + pad));
        Highlight();
        Show();
        Frames.Run(110, t => panel.Opacity = t);
    }

    public void Step(int d) => Select((_selected + d + _apps.Count) % _apps.Count);

    private void Select(int i)
    {
        if (i == _selected) return;
        _selected = i;
        Highlight();
    }

    private void Highlight()
    {
        for (var i = 0; i < _cells.Count; i++) _cells[i].Background = i == _selected ? Theme.Dark ? Theme.B(0x3DFFFFFF) : Theme.B(0x2E000000) : Brushes.Transparent;
        _name.Text = _apps[_selected].Name;
    }

    public DockItem Selected => _apps[_selected];

    public void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        _show.Stop();
        if (IsVisible && Content is FrameworkElement p) { IsHitTestVisible = false; Frames.Run(130, t => p.Opacity = 1 - t, Close); } else Close();
    }

    protected override void OnClosed(EventArgs e) { _show.Stop(); base.OnClosed(e); }
}
