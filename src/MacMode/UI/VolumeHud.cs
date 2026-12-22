using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MacMode.Interop;

namespace MacMode.UI;

/// <summary>Ses tuşlarına basınca ekranın altında beliren macOS göstergesi: hoparlör ve 16 bölme.</summary>
internal sealed class VolumeHud : ShellWindow
{
    private const double Side = 200, Shade = 30;
    private readonly Grid _panel;
    private readonly Border _icon = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 22) };
    private readonly List<Border> _segments = [];
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromMilliseconds(1100) };
    private Action? _cancel;
    public string Device { get; }

    public VolumeHud(MonitorInfo m) : base(activatable: false, perPixelAlpha: true)
    {
        Device = m.Device;
        Theme.Refresh(Engine.Current.Settings.Appearance);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 20) };
        for (var i = 0; i < 16; i++) { var s = new Border { Width = 9, Height = 8, Margin = new Thickness(.5, 0, .5, 0) }; _segments.Add(s); bar.Children.Add(s); }
        int side = m.Px(Side), pad = m.Px(Shade), x = m.Bounds.Left + (m.Bounds.Width - side) / 2, y = m.Bounds.Bottom - m.Px(DockWindow.ReservedHeight(Engine.Current.Settings) + 60) - side;
        var r = new RECT(x, y, x + side, y + side);
        _panel = Ui.GlassPanel(Glass.Capture(r), 18, new Grid { Width = Side, Height = Side, Children = { _icon, bar } });
        _panel.Margin = new Thickness(Shade);
        Content = _panel;
        IsHitTestVisible = false;
        Place(new RECT(r.Left - pad, r.Top - pad, r.Right + pad, r.Bottom + pad));
        var ex = (long)Native.GetWindowLongPtr(Hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(Hwnd, Native.GWL_EXSTYLE, (IntPtr)(ex | Native.WS_EX_TRANSPARENT)); // tıklamalar alttaki pencereye geçer
        _hide.Tick += (_, _) => { _hide.Stop(); _cancel = Frames.Run(350, t => _panel.Opacity = 1 - t, Close); };
    }

    public void Set(double level, bool muted)
    {
        _cancel?.Invoke();
        _panel.Opacity = 1;
        var n = muted ? 0 : (int)Math.Round(level * 16);
        _icon.Child = Glyph.Make(n == 0 ? "mute" : "speaker", 104, Theme.SubText);
        for (var i = 0; i < 16; i++) _segments[i].Background = i < n ? Theme.Text : Theme.Dark ? Theme.B(0x26FFFFFF) : Theme.B(0x1F000000);
        if (!IsVisible) Show();
        _hide.Stop();
        _hide.Start();
    }

    protected override void OnClosed(EventArgs e) { _hide.Stop(); base.OnClosed(e); }
}
