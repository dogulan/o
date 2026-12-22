using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MacMode.Interop;

namespace MacMode.UI;

/// <summary>Siyah ekran; birincil monitörde Apple logosu ve ince ilerleme çubuğu.</summary>
internal sealed class BootWindow : FadeWindow
{
    private const double BarWidth = 210;
    private readonly Border? _fill;
    private readonly StackPanel? _content;
    private double _shown, _target;
    private Action? _stop;

    public BootWindow(MonitorInfo m, bool showLogo) : base(activatable: false)
    {
        Cursor = Cursors.None;
        if (showLogo)
        {
            _fill = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            _content = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Opacity = 0,
                Children =
                {
                    new System.Windows.Shapes.Path { Data = Theme.AppleLogo, Fill = Brushes.White, Stretch = Stretch.Uniform, Height = 104, HorizontalAlignment = HorizontalAlignment.Center },
                    new Border
                    {
                        Width = BarWidth, Height = 6, Margin = new Thickness(0, 76, 0, 0), CornerRadius = new CornerRadius(3),
                        Background = Theme.B(0x3DFFFFFF), Child = _fill,
                    },
                },
            };
            Content = _content;
        }
        Place(m.Bounds);
    }

    public Task RevealLogo()
    {
        var tcs = new TaskCompletionSource();
        Frames.Run(450, t => _content!.Opacity = Frames.EaseOut(t), () => tcs.TrySetResult());
        return tcs.Task;
    }

    /// <summary>Çubuk hedefe yumuşakça yaklaşır; geri gitmez.</summary>
    public void Progress(double value)
    {
        _target = Math.Max(_target, Math.Clamp(value, 0, 1));
        if (_stop != null) return;
        EventHandler h = (_, _) =>
        {
            _shown += (_target - _shown) * 0.07;
            if (_target >= 1 && _shown > 0.995) _shown = 1;
            _fill!.Width = BarWidth * _shown;
        };
        CompositionTarget.Rendering += h;
        _stop = () => CompositionTarget.Rendering -= h;
    }

    public bool Full => _shown >= 1;

    protected override void OnClosed(EventArgs e) { _stop?.Invoke(); base.OnClosed(e); }
}
