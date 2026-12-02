using System;
using System.Collections.Generic;
using System.Windows.Threading;
using GlassShell.Core;
using GlassShell.Interop;

namespace GlassShell.Services;

/// <summary>Görev çubuğunda görünecek türden bir üst düzey pencere.</summary>
public sealed record TrackedWindow(IntPtr Hwnd, string ExePath);

/// <summary>
/// Açık uygulama pencerelerini izler (Windows görev çubuğunun kullandığı ölçütlerle).
/// Yoklama yok: Windows "shell hook" mesajlarıyla pencere açıldı/kapandı/öne geldi bildirir;
/// liste yalnızca o zaman (200 ms toplanarak) yeniden taranır.
/// </summary>
public sealed class WindowTracker
{
    private readonly DispatcherTimer _debounce;
    private readonly ShellNative.EnumWindowsProc _enumProc;
    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private readonly Dictionary<IntPtr, long> _lastActive = new();
    private readonly HashSet<IntPtr> _flashing = new();
    private readonly Dictionary<uint, string> _pidPaths = new();
    private readonly HashSet<uint> _seenPids = new();
    private List<TrackedWindow> _scan = new();
    private long _activationCounter;
    private bool _paused;

    public IReadOnlyList<TrackedWindow> Windows { get; private set; } = Array.Empty<TrackedWindow>();
    public IntPtr Foreground { get; private set; }

    /// <summary>Açık pencere kümesi değişti (yeni / kapanan pencere).</summary>
    public event Action? WindowsChanged;
    /// <summary>Öne gelen pencere veya dikkat isteyen (yanıp sönen) pencere değişti.</summary>
    public event Action? StateChanged;

    public WindowTracker()
    {
        _enumProc = EnumCallback;
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _debounce.Tick += (_, _) => { _debounce.Stop(); Refresh(); };
    }

    /// <summary>Oyun modunda taramayı durdur; uyanınca tek seferde tazele.</summary>
    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (!paused) Refresh();
        else _debounce.Stop();
    }

    public bool IsFlashing(IntPtr hwnd) => _flashing.Contains(hwnd);
    public long LastActive(IntPtr hwnd) => _lastActive.TryGetValue(hwnd, out var t) ? t : 0;

    /// <summary>TrayHost'tan gelen shell hook mesajları.</summary>
    public void OnShellHook(int code, IntPtr hwnd)
    {
        switch (code)
        {
            case ShellNative.HSHELL_WINDOWCREATED:
            case ShellNative.HSHELL_WINDOWDESTROYED:
            case ShellNative.HSHELL_WINDOWREPLACED:
                _flashing.Remove(hwnd);
                ScheduleRefresh();
                break;

            case ShellNative.HSHELL_WINDOWACTIVATED:
            case ShellNative.HSHELL_RUDEAPPACTIVATED:
                Foreground = hwnd;
                if (hwnd != IntPtr.Zero) _lastActive[hwnd] = ++_activationCounter;
                _flashing.Remove(hwnd);
                if (_paused) return;
                // Yeni bir pencere ilk kez öne geliyorsa listede olmayabilir (ör. gizliyken açılan)
                if (hwnd != IntPtr.Zero && !Contains(hwnd)) ScheduleRefresh();
                StateChanged?.Invoke();
                break;

            case ShellNative.HSHELL_FLASH:
                _flashing.Add(hwnd);
                if (!_paused) StateChanged?.Invoke();
                break;
        }
    }

    private bool Contains(IntPtr hwnd)
    {
        foreach (var w in Windows) if (w.Hwnd == hwnd) return true;
        return false;
    }

    public void ScheduleRefresh()
    {
        if (_paused) return;
        _debounce.Stop();
        _debounce.Start();
    }

    public void Refresh()
    {
        if (_paused) return;
        _scan = new List<TrackedWindow>();
        _seenPids.Clear();
        try
        {
            ShellNative.EnumWindows(_enumProc, IntPtr.Zero);
        }
        catch (Exception ex)
        {
            Log.Error("Pencereler taranamadı", ex);
        }

        Foreground = Native.GetForegroundWindow();
        bool changed = _scan.Count != Windows.Count;
        if (!changed)
            for (int i = 0; i < _scan.Count; i++)
                if (_scan[i] != Windows[i]) { changed = true; break; }

        // Kapanmış süreç ve pencerelerin kayıtlarını temizle (PID'ler yeniden kullanılabilir)
        foreach (var pid in new List<uint>(_pidPaths.Keys)) if (!_seenPids.Contains(pid)) _pidPaths.Remove(pid);
        var alive = new HashSet<IntPtr>();
        foreach (var w in _scan) alive.Add(w.Hwnd);
        foreach (var h in new List<IntPtr>(_lastActive.Keys)) if (!alive.Contains(h)) _lastActive.Remove(h);
        _flashing.IntersectWith(alive);

        Windows = _scan;
        if (changed) WindowsChanged?.Invoke();
        StateChanged?.Invoke();
    }

    private bool EnumCallback(IntPtr hwnd, IntPtr _)
    {
        if (!IsTaskbarWindow(hwnd, out uint pid)) return true;

        string cls = Native.GetClassName(hwnd);
        // UWP uygulamaları ApplicationFrameHost içinde çalışır; gerçek uygulamayı alt pencereden bul.
        if (cls == "ApplicationFrameWindow")
        {
            IntPtr core = ShellNative.FindWindowEx(hwnd, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
            if (core != IntPtr.Zero) Native.GetWindowThreadProcessId(core, out pid);
        }

        _seenPids.Add(pid);
        if (!_pidPaths.TryGetValue(pid, out var path))
        {
            path = ShellNative.GetProcessPath(pid) ?? "";
            _pidPaths[pid] = path;
        }
        if (path.Length == 0) return true;

        _scan.Add(new TrackedWindow(hwnd, path));
        return true;
    }

    private bool IsTaskbarWindow(IntPtr hwnd, out uint pid)
    {
        pid = 0;
        if (!Native.IsWindowVisible(hwnd)) return false;

        long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        bool appWindow = (ex & 0x00040000) != 0; // WS_EX_APPWINDOW
        if (!appWindow)
        {
            if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return false;
            if ((ex & Native.WS_EX_NOACTIVATE) != 0) return false;
            if (ShellNative.GetWindow(hwnd, ShellNative.GW_OWNER) != IntPtr.Zero) return false;
        }
        if (ShellNative.GetWindowTextLength(hwnd) == 0) return false;
        if (ShellNative.IsCloaked(hwnd)) return false; // başka sanal masaüstü / askıdaki UWP

        Native.GetWindowThreadProcessId(hwnd, out pid);
        if (pid == _ownPid) return false;

        string cls = Native.GetClassName(hwnd);
        return cls is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow");
    }

    // ================================================================= eylemler
    /// <summary>Pencereyi öne getir (simge durumundaysa geri yükle).</summary>
    public static void Activate(IntPtr hwnd)
    {
        if (ShellNative.IsIconic(hwnd)) ShellNative.ShowWindow(hwnd, ShellNative.SW_RESTORE);
        // Dock'a az önce tıklandığı için (son girdi bizde) Windows öne getirmeye izin verir.
        if (!Native.SetForegroundWindow(hwnd) || Native.GetForegroundWindow() != hwnd)
            ShellNative.SwitchToThisWindow(hwnd, true);
    }

    public static void Minimize(IntPtr hwnd) => ShellNative.ShowWindow(hwnd, ShellNative.SW_MINIMIZE);

    public static void Close(IntPtr hwnd) => Native.PostMessage(hwnd, ShellNative.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
}
