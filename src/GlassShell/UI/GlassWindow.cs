using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using GlassShell.Core;
using GlassShell.Interop;

namespace GlassShell.UI;

/// <summary>
/// Tüm yüzen cam pencerelerin (Çentik, Dock, Widget) temeli. Görev çubuğunda / Alt+Tab'da
/// görünmez, tıklanınca odak çalmaz.
///
/// İki çalışma biçimi vardır (tema "Cam efekti" ayarına göre):
/// - Bulanık (Acrylic / Blur): DWM bulanıklığı pencerenin TAMAMINI kaplar ve Windows 11 bunu
///   pencere bölgesine (region) göre kırpmaz. Bu yüzden pencere her an tam olarak görünen şekil
///   kadardır; köşeleri Windows 11'in kendi yuvarlatması (DWM) verir.
/// - Ultra Performans (Solid): "layered" pencere; bulanıklık yok, WPF şekli piksel piksel
///   kenar yumuşatmalı çizer (tam hap şekli mümkün), şeffaf yerler tıklamayı geçirir.
/// Mod değişince pencere yeniden oluşturulur (bkz. IModule.Recreate).
/// </summary>
public class GlassWindow : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

    /// <summary>Windows 11'in yuvarlak pencere köşesi yarıçapı (DIP).</summary>
    public const double DwmCornerRadius = 8;

    /// <summary>
    /// Pencere tanıtıcısı; her seferinde Windows'tan okunur. (Önceden SourceInitialized'da saklanıyordu,
    /// ama WPF bazı olayları — SizeChanged, Loaded — bundan önce tetikleyebiliyor; Windows testinde
    /// Dock bu yüzden açılışta yerleşemiyor ve sol üstte kalıyordu.)
    /// </summary>
    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// <summary>true: Ultra Performans (layered, bulanıklık yok, serbest şekil).</summary>
    public bool Layered { get; }

    /// <summary>true ise pencere tıklamayla öne gelmez/odak almaz (çentik, dock).</summary>
    protected bool NoActivate { get; init; } = true;

    public GlassWindow()
    {
        Layered = IsLayeredMode(App.Settings.Current.Theme);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = Layered;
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

    public static bool IsLayeredMode(ThemeSettings t) => t.Backdrop == BackdropMode.Solid;

    /// <summary>Kabuğun WPF'te çizilecek köşe yarıçapı: layered'da istenen, bulanık modda DWM'inki (0 = DWM yuvarlatır).</summary>
    protected double ShellRadius(double desired) => Layered ? desired : 0;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        int ex = Native.WS_EX_TOOLWINDOW;
        if (NoActivate) ex |= Native.WS_EX_NOACTIVATE;
        Native.AddExStyle(Handle, ex);

        if (HwndSource.FromHwnd(Handle) is { } src)
        {
            if (!Layered && src.CompositionTarget is not null)
                src.CompositionTarget.BackgroundColor = Colors.Transparent;
            if (NoActivate) src.AddHook(NoActivateHook);
        }

        if (!Layered)
        {
            // WPF'in saydam pikselleri bulanıklığı göstersin
            var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(Handle, ref m);
            if (Native.IsWindows11)
                Native.SetDwm(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, Native.DWMWCP_ROUND);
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
        // Mod türü (layered / bulanık) değiştiyse pencere zaten yeniden oluşturulacak.
        if (Handle != IntPtr.Zero && IsLayeredMode(t) == Layered) ApplyBackdrop(t);
    }

    private void ApplyBackdrop(ThemeSettings t)
    {
        if (Layered) return; // tüm çizim WPF'te
        var tint = ThemeManager.Parse(t.Tint, Colors.Black);
        WindowEffects.Apply(Handle, t.Backdrop, tint, t.TintOpacity);
        if (Native.IsWindows11)
        {
            // DWM'in çizdiği ince, yuvarlak kenarlık: camın sınırını belli eder
            var stroke = ThemeManager.IsLight(t) ? Blend(tint, Colors.Black, 0.18) : Blend(tint, Colors.White, 0.22);
            Native.SetDwm(Handle, Native.DWMWA_BORDER_COLOR, (uint)(stroke.R | (stroke.G << 8) | (stroke.B << 16)));
        }
    }

    private static Color Blend(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public double DpiScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>Pencereyi fiziksel piksel cinsinden konumlandır ve boyutlandır (tek çağrı, titreme yok).</summary>
    protected void SetBoundsPx(int x, int y, int w, int h)
    {
        if (Handle == IntPtr.Zero) return;
        Native.SetWindowPos(Handle, Topmost ? Native.HWND_TOPMOST : IntPtr.Zero, x, y, Math.Max(1, w), Math.Max(1, h),
            Native.SWP_NOACTIVATE | (Topmost ? 0u : 0x0004u /*NOZORDER*/));
    }

    /// <summary>
    /// Pencereyi bir monitöre taşır (farklı DPI varsa WPF yeniden ölçekler), sonra place ile
    /// son konumu hesaplar. place çağrıldığında DpiScale hedef monitörün ölçeğidir.
    /// </summary>
    protected void PlaceOnMonitor(MonitorInfo mon, Func<MonitorInfo, int, int, (int x, int y)> place)
    {
        if (Handle == IntPtr.Zero) return;
        const uint flags = Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
        const uint noZ = 0x0004;
        Native.GetWindowRect(Handle, out var cur);
        if (Native.MonitorFromWindow(Handle, Native.MONITOR_DEFAULTTONEAREST) != MonitorHandle(mon))
            Native.SetWindowPos(Handle, IntPtr.Zero, mon.Bounds.Left, mon.Bounds.Top, 0, 0, flags | noZ);
        Native.GetWindowRect(Handle, out var r);
        var (x, y) = place(mon, r.Width, r.Height);
        if (x != cur.Left || y != cur.Top || r.Left != cur.Left || r.Top != cur.Top)
            Native.SetWindowPos(Handle, Topmost ? Native.HWND_TOPMOST : IntPtr.Zero, x, y, 0, 0, flags | (Topmost ? 0u : noZ));

        // WPF kendi Left/Top değerlerini tutar ve içerik boyutu değişince (SizeToContent) pencereyi
        // o değerlere geri taşıyabilir: Windows testinde Dock bu yüzden sol üst köşede kalıyordu.
        // WPF'in değerlerini de aynı konuma eşitle (DIP = piksel / ölçek).
        double s = DpiScale;
        if (s > 0)
        {
            _syncingPosition = true;
            try
            {
                Left = x / s;
                Top = y / s;
            }
            finally
            {
                _syncingPosition = false;
            }
        }
    }

    private bool _syncingPosition;
    /// <summary>Konum WPF'e eşitlenirken tetiklenen olayları alt sınıflar yok sayabilir.</summary>
    protected bool IsSyncingPosition => _syncingPosition;

    private static IntPtr MonitorHandle(MonitorInfo mon)
    {
        var pt = new Native.POINT { X = mon.Bounds.Left + 1, Y = mon.Bounds.Top + 1 };
        return MonitorFromPoint(pt, Native.MONITOR_DEFAULTTONEAREST);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Native.POINT pt, uint flags);
}
