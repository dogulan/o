using System.Diagnostics;
using System.Windows.Threading;
using MacMode.Core;
using MacMode.Interop;

namespace MacMode.Sys;

/// <param name="Aumid">Varsa AppUserModelID</param>
internal sealed record AppWindow(IntPtr Hwnd, uint Pid, string Path, string? Aumid, string Title);

/// <summary>Açık pencereleri WinEvent ile izler (yoklama yok, enjeksiyon yok).</summary>
internal sealed class WindowTracker : IDisposable
{
    private readonly List<IntPtr> _hooks = [];
    private readonly Native.WinEventProc _proc;
    private readonly DispatcherTimer _refresh;
    private readonly Dictionary<IntPtr, (string? Aumid, string Path, uint Pid)> _identity = [];
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);
    private readonly uint _own = (uint)Environment.ProcessId;

    public IReadOnlyList<AppWindow> Windows { get; private set; } = [];
    /// <summary>Son etkin uygulama penceresi (kendi pencerelerimiz sayılmaz). Sıfır = masaüstü.</summary>
    public IntPtr Active { get; private set; }

    public event Action? WindowsChanged;
    public event Action? ActiveChanged;
    /// <summary>Etkin uygulamanın bir penceresi taşındı, boyutlandı, küçültüldü ya da adı değişti.</summary>
    public event Action<IntPtr>? Moved;
    /// <summary>Pencere listesi yeniden okundu (değişmemiş olabilir).</summary>
    public event Action? Refreshed;
    /// <summary>Windows'un Başlat menüsü öne geldi.</summary>
    public event Action? StartMenuOpened;

    private IntPtr _moveHook;

    public WindowTracker()
    {
        _refresh = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
        _refresh.Tick += (_, _) => { _refresh.Stop(); Refresh(); };
        _proc = OnEvent;
        Hook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND);
        Hook(Native.EVENT_SYSTEM_MINIMIZESTART, Native.EVENT_SYSTEM_MINIMIZEEND);
        Hook(Native.EVENT_OBJECT_DESTROY, Native.EVENT_OBJECT_HIDE);
        Hook(Native.EVENT_OBJECT_CLOAKED, Native.EVENT_OBJECT_UNCLOAKED);
        Refresh();
        SetActive(Native.GetForegroundWindow());
    }

    private void Hook(uint min, uint max)
    {
        var h = Native.SetWinEventHook(min, max, IntPtr.Zero, _proc, 0, 0, 2 /* OUTOFCONTEXT | SKIPOWNPROCESS */);
        if (h != IntPtr.Zero) _hooks.Add(h);
    }

    private void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time)
    {
        if (obj != 0 || child != 0 || hwnd == IntPtr.Zero) return;
        switch (ev)
        {
            case Native.EVENT_SYSTEM_FOREGROUND:
                if (StartMenuOpened != null && IsStartMenu(hwnd)) { StartMenuOpened(); break; }
                SetActive(hwnd);
                Queue();
                break;
            case Native.EVENT_OBJECT_LOCATIONCHANGE or Native.EVENT_OBJECT_NAMECHANGE:
                Moved?.Invoke(hwnd);
                break;
            case Native.EVENT_OBJECT_DESTROY:
                if (_identity.Remove(hwnd)) Queue();
                break;
            default:
                if (Native.GetAncestor(hwnd, 2) != hwnd) return; // yalnızca üst düzey pencereler
                if (ev is Native.EVENT_SYSTEM_MINIMIZESTART or Native.EVENT_SYSTEM_MINIMIZEEND) Moved?.Invoke(hwnd);
                Queue();
                break;
        }
    }

    private void Queue() { if (!_refresh.IsEnabled) _refresh.Start(); }

    private void SetActive(IntPtr hwnd)
    {
        hwnd = Native.GetAncestor(hwnd, 2) is var root && root != IntPtr.Zero ? root : hwnd;
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == _own || hwnd == IntPtr.Zero) return;
        if (IsTransient(hwnd)) return;
        var desktop = IsDesktop(hwnd);
        var now = desktop ? IntPtr.Zero : hwnd;

        if (_moveHook != IntPtr.Zero) { Native.UnhookWinEvent(_moveHook); _moveHook = IntPtr.Zero; }
        if (!desktop)
        {
            // Yalnızca etkin pencerenin iş parçacığı dinlenir; imleç hareketleri gibi gürültü gelmez.
            var tid = Native.GetWindowThreadProcessId(hwnd, out _);
            _moveHook = Native.SetWinEventHook(Native.EVENT_OBJECT_LOCATIONCHANGE, Native.EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, _proc, 0, tid, 2);
        }
        Active = now;
        ActiveChanged?.Invoke();
    }

    /// <summary>Etkin uygulamayı olaylara bakmadan yeniden belirler; öndeki pencere bizimse en son kullanılan uygulama seçilir.</summary>
    public void Sync()
    {
        var h = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(h, out var pid);
        if (h == IntPtr.Zero || pid == _own) h = Windows.FirstOrDefault(w => !Native.IsIconic(w.Hwnd))?.Hwnd ?? IntPtr.Zero;
        if (h != IntPtr.Zero && h != Active) SetActive(h);
    }

    private static bool IsStartMenu(IntPtr h)
    {
        if (Native.ClassName(h) != "Windows.UI.Core.CoreWindow") return false;
        Native.GetWindowThreadProcessId(h, out var pid);
        return Native.ProcessPath(pid)?.EndsWith("\\StartMenuExperienceHost.exe", StringComparison.OrdinalIgnoreCase) == true;
    }

    public static bool IsDesktop(IntPtr h) => h == Native.GetShellWindow() || h == Native.GetDesktopWindow() || Native.ClassName(h) is "Progman" or "WorkerW";

    /// <summary>Alt+Tab, görev çubuğu, Başlat gibi geçici kabuk yüzeyleri "etkin uygulama" sayılmaz.</summary>
    private static bool IsTransient(IntPtr h) => Native.ClassName(h) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "ForegroundStaging"
        or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" or "TaskSwitcherWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland"
        or "Windows.UI.Core.CoreWindow";

    public void Refresh()
    {
        var list = new List<AppWindow>();
        Native.EnumWindows((h, _) => { if (Describe(h) is { } w) list.Add(w); return true; }, IntPtr.Zero);
        var changed = list.Count != Windows.Count || !list.Select(w => (w.Hwnd, w.Aumid, w.Path)).ToHashSet().SetEquals(Windows.Select(w => (w.Hwnd, w.Aumid, w.Path)));
        Windows = list; // EnumWindows z-sırasında gelir: ilk pencere en son kullanılandır
        if (Active != IntPtr.Zero && !Native.IsWindow(Active)) SetActive(Native.GetForegroundWindow());
        if (changed) WindowsChanged?.Invoke();
        Refreshed?.Invoke();
    }

    private AppWindow? Describe(IntPtr h)
    {
        if (!Native.IsWindowVisible(h)) return null;
        var ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
        var app = (ex & Native.WS_EX_APPWINDOW) != 0;
        if (!app && ((ex & (Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE)) != 0 || Native.GetWindow(h, 4) != IntPtr.Zero)) return null;
        if (Native.GetWindowTextLength(h) == 0 || Native.IsCloaked(h) || IsDesktop(h)) return null;
        Native.GetWindowThreadProcessId(h, out var pid);
        if (pid == _own) return null;
        if (!_identity.TryGetValue(h, out var id)) _identity[h] = id = Identify(h, pid);
        return new AppWindow(h, id.Pid, id.Path, id.Aumid, Native.WindowText(h));
    }

    private static (string?, string, uint) Identify(IntPtr h, uint pid)
    {
        string? aumid = null;
        Log.Try("AUMID", () => aumid = ShellItems.WindowAumid(h));
        if (Native.ClassName(h) == "ApplicationFrameWindow")
        {
            // UWP: gerçek süreç, çerçevenin içindeki CoreWindow'a aittir
            var core = Native.FindWindowEx(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
            if (core != IntPtr.Zero) Native.GetWindowThreadProcessId(core, out pid);
        }
        if (aumid == null) Log.Try("Paket kimliği", () => aumid = Native.ProcessAumid(pid));
        return (aumid, Native.ProcessPath(pid) ?? "", pid);
    }

    public AppWindow? ActiveWindow => Active == IntPtr.Zero ? null : Windows.FirstOrDefault(w => w.Hwnd == Active) ?? Describe(Active);

    /// <summary>Kullanıcıya gösterilecek kısa uygulama adı.</summary>
    public static string FriendlyName(string path)
    {
        if (path.Length == 0) return "Finder";
        if (Names.TryGetValue(path, out var n)) return n;
        var file = Path.GetFileNameWithoutExtension(path);
        n = file.ToLowerInvariant() switch
        {
            "explorer" => "Finder",
            "chrome" => "Chrome",
            "msedge" => "Edge",
            "firefox" => "Firefox",
            "code" => "VS Code",
            "windowsterminal" or "cmd" or "powershell" or "pwsh" or "conhost" or "openconsole" => "Terminal",
            "notepad" => "Notlar",
            "steam" or "steamwebhelper" => "Steam",
            "spotify" => "Spotify",
            "systemsettings" => "Sistem Ayarları",
            "taskmgr" => "Etkinlik Monitörü",
            _ => null!,
        };
        if (n == null)
        {
            string? desc = null;
            try { desc = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            n = string.IsNullOrEmpty(desc) || desc.Length > 32 ? char.ToUpperInvariant(file[0]) + file[1..] : desc;
        }
        return Names[path] = n;
    }

    public static void Activate(IntPtr h)
    {
        if (Native.IsIconic(h)) Native.ShowWindowAsync(h, Native.SW_RESTORE);
        if (!Native.SetForegroundWindow(h)) Native.SwitchToThisWindow(h, true);
    }

    public static void CloseWindow(IntPtr h) => Native.PostMessage(h, Native.WM_SYSCOMMAND, 0xF060, IntPtr.Zero);
    public static void Minimize(IntPtr h) => Native.PostMessage(h, Native.WM_SYSCOMMAND, 0xF020, IntPtr.Zero);
    public static void ToggleZoom(IntPtr h) => Native.PostMessage(h, Native.WM_SYSCOMMAND, Native.IsZoomed(h) ? 0xF120 : 0xF030, IntPtr.Zero);

    public void Dispose()
    {
        _refresh.Stop();
        foreach (var h in _hooks) Native.UnhookWinEvent(h);
        if (_moveHook != IntPtr.Zero) Native.UnhookWinEvent(_moveHook);
        _hooks.Clear();
        _moveHook = IntPtr.Zero;
    }
}
