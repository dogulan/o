using System;
using System.Collections.Generic;
using System.Windows.Threading;
using GlassShell.Interop;

namespace GlassShell.Core;

/// <summary>
/// Tam ekran (oyun / video / sunum) algılayıcı.
/// - Ön plan penceresi değiştiğinde Windows bize anında haber verir (SetWinEventHook, sıfır maliyet).
/// - Pencere yerinde tam ekrana geçerse (F11, kenarlıksız oyun) diye seyrek bir kontrol daha yapılır
///   (varsayılan 2 sn; birkaç sistem çağrısı, ölçülemeyecek kadar küçük CPU).
/// Tam ekran algılanınca <see cref="SuspendChanged"/> tetiklenir ve tüm modüller uyur.
/// </summary>
public sealed class PerformanceGuard : IDisposable
{
    private readonly DispatcherTimer _poll;
    private readonly Native.WinEventProc _hookProc; // GC toplamasın diye alan olarak tutuluyor
    private IntPtr _hook;
    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private bool _enabled = true;
    private bool _manualPause;

    /// <summary>Şu an tam ekran bir uygulama algılandı mı?</summary>
    public bool FullscreenDetected { get; private set; }

    /// <summary>Kullanıcı tepsiden "Duraklat" dedi mi?</summary>
    public bool ManualPause
    {
        get => _manualPause;
        set { _manualPause = value; Raise(); }
    }

    /// <summary>Modüller uyumalı mı? (tam ekran veya elle duraklatma)</summary>
    public bool IsSuspended => _manualPause || (_enabled && FullscreenDetected);

    public event Action<bool>? SuspendChanged;
    /// <summary>Seyrek kontrol döngüsünün her turunda (varsayılan 2 sn) tetiklenir.</summary>
    public event Action? Polled;

    private bool _lastRaised;

    public PerformanceGuard()
    {
        _poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(2000) };
        _poll.Tick += (_, _) => { Check(); Polled?.Invoke(); };
        _hookProc = OnForegroundChanged;
    }

    public void Start(GeneralSettings s)
    {
        Configure(s);
        if (_hook == IntPtr.Zero)
        {
            _hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _hookProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
        }
        Check();
    }

    public void Configure(GeneralSettings s)
    {
        _enabled = s.GameModeEnabled;
        _poll.Interval = TimeSpan.FromMilliseconds(Math.Clamp(s.GameModePollMs, 500, 10000));
        if (_enabled) _poll.Start(); else _poll.Stop();
        Check();
    }

    private void OnForegroundChanged(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        // OUTOFCONTEXT kancası, kancayı kuran thread'in (UI) mesaj döngüsünde çağrılır.
        Check();
    }

    public void Check()
    {
        bool fs = _enabled && DetectFullscreen();
        if (fs != FullscreenDetected)
        {
            FullscreenDetected = fs;
            Log.Info(fs ? "Tam ekran algılandı -> oyun modu (uyku)" : "Tam ekran bitti -> uyanılıyor");
        }
        Raise();
    }

    private void Raise()
    {
        bool s = IsSuspended;
        if (s == _lastRaised) return;
        _lastRaised = s;
        SuspendChanged?.Invoke(s);
    }

    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow", // Başlat menüsü, arama vb.
        "XamlExplorerHostIslandWindow", "TopLevelWindowForOverflowXamlIsland",
    };

    private bool DetectFullscreen()
    {
        // 1) Windows'un kendi bildirimi (D3D özel tam ekran, sunum modu, tam ekran uygulama)
        if (Native.SHQueryUserNotificationState(out var state) == 0)
        {
            if (state is Native.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                      or Native.QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE)
                return true;
        }

        // 2) Ön plan penceresi bulunduğu monitörü tamamen kaplıyor mu? (kenarlıksız oyunlar, F11 tarayıcı)
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || !Native.IsWindowVisible(fg)) return false;

        Native.GetWindowThreadProcessId(fg, out uint pid);
        if (pid == _ownPid) return false;

        string cls = Native.GetClassName(fg);
        if (ShellClasses.Contains(cls)) return false;

        if (!Native.GetWindowRect(fg, out var r)) return false;
        IntPtr mon = Native.MonitorFromWindow(fg, Native.MONITOR_DEFAULTTONEAREST);
        var mi = new Native.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFOEX>() };
        if (!Native.GetMonitorInfo(mon, ref mi)) return false;

        // Tam ekran pencere monitörle birebir örtüşür. Maksimize pencereler ise yeniden boyutlandırma
        // kenarlığı kadar (~8 px) monitör dışına taşar; görev çubuğu otomatik gizliyken bile
        // onları "oyun" sanmamak için taşmaya en fazla 2 px tolerans veriyoruz.
        var m = mi.rcMonitor;
        bool covers = r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
        bool tight = m.Left - r.Left <= 2 && m.Top - r.Top <= 2 && r.Right - m.Right <= 2 && r.Bottom - m.Bottom <= 2;
        return covers && tight;
    }

    public void Dispose()
    {
        _poll.Stop();
        if (_hook != IntPtr.Zero)
        {
            Native.UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
