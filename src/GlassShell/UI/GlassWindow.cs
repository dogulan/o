using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using GlassShell.Core;
using GlassShell.Interop;

namespace GlassShell.UI;

/// <summary>
/// Tüm yüzen cam pencerelerin (Çentik, Dock, Widget) temeli:
/// - Görev çubuğunda / Alt+Tab'da görünmez, tıklanınca odak çalmaz.
/// - Windows'un DWM Acrylic/Blur efektini kullanır; şekli pencere bölgesiyle (region) verilir.
/// - "Düz" (Ultra Performans) modunda bulanıklık tamamen kapanır.
/// </summary>
public class GlassWindow : Window
{
    private BackdropMode _backdrop = BackdropMode.Acrylic;

    public IntPtr Handle { get; private set; }

    /// <summary>true ise pencere tıklamayla öne gelmez/odak almaz (çentik, dock).</summary>
    protected bool NoActivate { get; init; } = true;

    public GlassWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        FontFamily = Ui.TextFont;
        SourceInitialized += OnSourceInitialized;
        ThemeManager.ThemeChanged += OnThemeChanged;
        Closed += (_, _) => ThemeManager.ThemeChanged -= OnThemeChanged;
    }

    public BackdropMode Backdrop => _backdrop;
    protected bool UsesRegion => _backdrop != BackdropMode.Solid;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        Handle = new WindowInteropHelper(this).Handle;
        int ex = Native.WS_EX_TOOLWINDOW;
        if (NoActivate) ex |= Native.WS_EX_NOACTIVATE;
        Native.AddExStyle(Handle, ex);

        if (Native.IsWindows11)
        {
            // DWM'in kendi köşe yuvarlamasını ve 1px kenarlığını kapat; şekli biz veriyoruz.
            Native.SetDwm(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, Native.DWMWCP_DONOTROUND);
            Native.SetDwm(Handle, Native.DWMWA_BORDER_COLOR, Native.DWMWA_COLOR_NONE);
        }

        if (NoActivate && HwndSource.FromHwnd(Handle) is { } src)
            src.AddHook(NoActivateHook);

        ApplyBackdrop(App.Settings.Current.Theme);
    }

    private static IntPtr NoActivateHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(Native.MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }

    private void OnThemeChanged(ThemeSettings t)
    {
        if (Handle != IntPtr.Zero) ApplyBackdrop(t);
    }

    protected virtual void ApplyBackdrop(ThemeSettings t)
    {
        var old = _backdrop;
        _backdrop = t.Backdrop;
        var tint = ThemeManager.Parse(t.Tint, Colors.Black);
        WindowEffects.Apply(Handle, t.Backdrop, tint, t.TintOpacity);
        if (_backdrop == BackdropMode.Solid && old != BackdropMode.Solid)
            WindowEffects.ClearRegion(Handle);
        OnBackdropChanged();
    }

    /// <summary>Alt sınıflar bölgeyi (şekli) yeniden hesaplamak için override eder.</summary>
    protected virtual void OnBackdropChanged() { }

    public double DpiScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>DIP cinsinden bir dikdörtgeni pencere bölgesi olarak ayarlar (bulanıklığın şekli).</summary>
    protected void SetShape(Rect dip, double radius, bool topSquare)
    {
        if (Handle == IntPtr.Zero || !UsesRegion) return;
        double s = DpiScale;
        WindowEffects.SetRoundRegion(Handle,
            (int)Math.Round(dip.X * s), (int)Math.Round(dip.Y * s),
            (int)Math.Round(dip.Width * s), (int)Math.Round(dip.Height * s),
            (int)Math.Round(radius * s), topSquare);
    }

    /// <summary>
    /// Pencereyi fiziksel piksel koordinatlarıyla bir monitöre yerleştirir.
    /// place: (monitör sınırları, pencerenin piksel boyutu) -> sol üst köşe.
    /// </summary>
    protected void PlaceOnMonitor(MonitorInfo mon, Func<Native.RECT, int, int, (int x, int y)> place)
    {
        if (Handle == IntPtr.Zero) return;
        const uint flags = Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
        // Önce monitöre taşı: farklı DPI varsa WPF pencereyi yeniden ölçekler.
        Native.SetWindowPos(Handle, IntPtr.Zero, mon.Bounds.Left, mon.Bounds.Top, 0, 0, flags | 0x0004 /*NOZORDER*/);
        Native.GetWindowRect(Handle, out var r);
        var (x, y) = place(mon.Bounds, r.Width, r.Height);
        Native.SetWindowPos(Handle, Topmost ? Native.HWND_TOPMOST : IntPtr.Zero, x, y, 0, 0,
            flags | (Topmost ? 0u : 0x0004u));
    }
}
