using System;
using System.Runtime.InteropServices;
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
/// - "Ultra Performans" modunda bulanıklık kapanır, DWM düz yarı saydam renk çizer.
///
/// Neden "layered" (AllowsTransparency) değil? Windows, layered pencerelerde bulanıklığı
/// pencere bölgesine göre kırpmıyor; bulanık dikdörtgen tüm pencereyi kaplıyordu (v0.1 hatası).
/// Normal pencere + DwmExtendFrameIntoClientArea ile WPF saydamlığı korunur ve DWM bölgeye uyar.
/// </summary>
public class GlassWindow : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

    private Rect _shapeDip;
    private double _shapeRadius;
    private bool _shapeTopSquare;
    private bool _hasShape;

    public IntPtr Handle { get; private set; }

    /// <summary>true ise pencere tıklamayla öne gelmez/odak almaz (çentik, dock).</summary>
    protected bool NoActivate { get; init; } = true;

    public GlassWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = false;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        FontFamily = Ui.TextFont;
        SourceInitialized += OnSourceInitialized;
        DpiChanged += (_, _) => ReapplyShape();
        ThemeManager.ThemeChanged += OnThemeChanged;
        Closed += (_, _) => ThemeManager.ThemeChanged -= OnThemeChanged;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        Handle = new WindowInteropHelper(this).Handle;
        int ex = Native.WS_EX_TOOLWINDOW;
        if (NoActivate) ex |= Native.WS_EX_NOACTIVATE;
        Native.AddExStyle(Handle, ex);

        if (HwndSource.FromHwnd(Handle) is { } src)
        {
            // WPF'in saydam pikselleri gerçekten saydam kalsın (siyah değil)
            if (src.CompositionTarget is not null)
                src.CompositionTarget.BackgroundColor = Colors.Transparent;
            if (NoActivate) src.AddHook(NoActivateHook);
        }
        var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(Handle, ref m);

        if (Native.IsWindows11)
        {
            // DWM'in kendi köşe yuvarlamasını ve 1px kenarlığını kapat; şekli biz veriyoruz.
            Native.SetDwm(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, Native.DWMWCP_DONOTROUND);
            Native.SetDwm(Handle, Native.DWMWA_BORDER_COLOR, Native.DWMWA_COLOR_NONE);
        }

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
        var tint = ThemeManager.Parse(t.Tint, Colors.Black);
        WindowEffects.Apply(Handle, t.Backdrop, tint, t.TintOpacity);
        OnBackdropChanged();
    }

    /// <summary>Alt sınıflar bölgeyi (şekli) yeniden hesaplamak için override eder.</summary>
    protected virtual void OnBackdropChanged() => ReapplyShape();

    public double DpiScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>
    /// DIP cinsinden bir dikdörtgeni pencerenin şekli yapar: bulanıklık, çizim ve fare tıklamaları
    /// yalnızca bu alanın içinde olur, dışı tamamen "yok" sayılır.
    /// </summary>
    protected void SetShape(Rect dip, double radius, bool topSquare)
    {
        _shapeDip = dip;
        _shapeRadius = radius;
        _shapeTopSquare = topSquare;
        _hasShape = true;
        ReapplyShape();
    }

    private void ReapplyShape()
    {
        if (Handle == IntPtr.Zero || !_hasShape) return;
        double s = DpiScale;
        var dip = _shapeDip;
        WindowEffects.SetRoundRegion(Handle,
            (int)Math.Round(dip.X * s), (int)Math.Round(dip.Y * s),
            (int)Math.Round(dip.Width * s), (int)Math.Round(dip.Height * s),
            (int)Math.Round(_shapeRadius * s), _shapeTopSquare);
    }

    /// <summary>
    /// Pencereyi fiziksel piksel koordinatlarıyla bir monitöre yerleştirir.
    /// place: (monitör, pencerenin piksel boyutu) -> sol üst köşe. Lambda çağrıldığında
    /// pencere zaten hedef monitördedir, yani DpiScale o monitörün ölçeğidir.
    /// </summary>
    protected void PlaceOnMonitor(MonitorInfo mon, Func<MonitorInfo, int, int, (int x, int y)> place)
    {
        if (Handle == IntPtr.Zero) return;
        const uint flags = Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
        const uint noZ = 0x0004; // SWP_NOZORDER
        // Önce monitöre taşı: farklı DPI varsa WPF pencereyi yeniden ölçekler.
        Native.SetWindowPos(Handle, IntPtr.Zero, mon.Bounds.Left, mon.Bounds.Top, 0, 0, flags | noZ);
        Native.GetWindowRect(Handle, out var r);
        var (x, y) = place(mon, r.Width, r.Height);
        Native.SetWindowPos(Handle, Topmost ? Native.HWND_TOPMOST : IntPtr.Zero, x, y, 0, 0, flags | (Topmost ? 0u : noZ));
    }
}
