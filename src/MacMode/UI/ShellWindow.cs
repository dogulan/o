using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using MacMode.Interop;

namespace MacMode.UI;

/// <summary>
/// Kabuk pencerelerinin tabanı: çerçevesiz, Alt+Tab'da görünmez, fiziksel piksele göre yerleşir
/// (farklı ölçekli çoklu monitörlerde kaymaz).
/// </summary>
internal class ShellWindow : Window
{
    private readonly bool _activatable;
    private RECT? _bounds;
    private bool _placing;

    public IntPtr Hwnd { get; private set; }

    public ShellWindow(bool activatable, bool perPixelAlpha)
    {
        _activatable = activatable;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = activatable;
        Topmost = true;
        AllowsTransparency = perPixelAlpha;
        Background = perPixelAlpha ? Brushes.Transparent : Brushes.Black;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = Theme.Font;
        FontSize = 13;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        Title = "Mac Mode";
    }

    /// <summary>Pencereyi ekran pikselleriyle yerleştirir; gerekirse tanıtıcıyı oluşturur.</summary>
    public void Place(RECT r)
    {
        _bounds = r;
        if (Hwnd == IntPtr.Zero) new WindowInteropHelper(this).EnsureHandle();
        ApplyBounds();
    }

    private void ApplyBounds()
    {
        if (_bounds is not { } r || _placing) return;
        _placing = true;
        // İki kez: ilk çağrı başka DPI'lı ekrana taşıyıp boyutu değiştirebilir.
        for (var i = 0; i < 2; i++)
            Native.SetWindowPos(Hwnd, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        _placing = false;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Hwnd = new WindowInteropHelper(this).Handle;
        var ex = (long)Native.GetWindowLongPtr(Hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW;
        if (!_activatable) ex |= Native.WS_EX_NOACTIVATE;
        Native.SetWindowLongPtr(Hwnd, Native.GWL_EXSTYLE, (IntPtr)ex);
        var noRound = 1;
        Native.DwmSetWindowAttribute(Hwnd, 33, ref noRound, 4);
        HwndSource.FromHwnd(Hwnd)!.AddHook(Hook);
    }

    private IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == Native.WM_MOUSEACTIVATE && !_activatable) { handled = true; return 3; } // MA_NOACTIVATE
        return OnMessage((uint)msg, w, l, ref handled);
    }

    protected virtual IntPtr OnMessage(uint msg, IntPtr w, IntPtr l, ref bool handled) => IntPtr.Zero;

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ApplyBounds();
    }
}

/// <summary>Tam ekran, sabit alfalı pencere: soldurmayı DWM (GPU) yapar, 4K'da bile akıcıdır.</summary>
internal class FadeWindow : ShellWindow
{
    private double _alpha;
    private Action? _cancel;

    public FadeWindow(bool activatable) : base(activatable, perPixelAlpha: false) { }

    public double Alpha
    {
        get => _alpha;
        set { _alpha = Math.Clamp(value, 0, 1); Native.SetLayeredWindowAttributes(Hwnd, 0, (byte)Math.Round(_alpha * 255), 2); }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var ex = (long)Native.GetWindowLongPtr(Hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_LAYERED;
        Native.SetWindowLongPtr(Hwnd, Native.GWL_EXSTYLE, (IntPtr)ex);
        Alpha = 0;
    }

    public Task FadeTo(double target, int ms)
    {
        _cancel?.Invoke();
        var from = _alpha;
        var tcs = new TaskCompletionSource();
        var stop = Frames.Run(ms, t => Alpha = from + (target - from) * Frames.EaseInOut(t), () => tcs.TrySetResult());
        _cancel = () => { stop(); tcs.TrySetResult(); };
        return tcs.Task;
    }
}

/// <summary>Kare eşzamanlı animasyon. Yalnızca çalışırken CompositionTarget'a bağlanır; boşta CPU harcamaz.</summary>
internal static class Frames
{
    public static double EaseInOut(double t) => t < .5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2;
    /// <summary>Hafifçe aşıp yerine oturan yay (macOS panelleri).</summary>
    public static double Spring(double t) => 1 - Math.Exp(-6.2 * t) * Math.Cos(6.6 * t) * (1 - t);
    public static double EaseOut(double t) => 1 - Math.Pow(1 - t, 3);

    /// <returns>Animasyonu iptal eden eylem (tamamlandı çağrısı yapılmaz).</returns>
    public static Action Run(int ms, Action<double> step, Action? done = null)
    {
        var sw = Stopwatch.StartNew();
        EventHandler? h = null;
        h = (_, _) =>
        {
            var t = ms <= 0 ? 1 : Math.Min(1, sw.Elapsed.TotalMilliseconds / ms);
            step(t);
            if (t < 1) return;
            CompositionTarget.Rendering -= h;
            done?.Invoke();
        };
        CompositionTarget.Rendering += h;
        return () => CompositionTarget.Rendering -= h;
    }
}
