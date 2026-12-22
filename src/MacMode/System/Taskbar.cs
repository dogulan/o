using System.Runtime.InteropServices;
using MacMode.Interop;

namespace MacMode.Sys;

/// <summary>Windows görev çubuğunu gizler/gösterir. explorer.exe'ye dokunmaz; yalnızca penceresini gizler.</summary>
internal static class Taskbar
{
    public const int AutoHide = 1;

    public static List<IntPtr> Windows(bool secondary)
    {
        var list = new List<IntPtr>();
        var main = Native.FindWindow("Shell_TrayWnd", null);
        if (main != IntPtr.Zero) list.Add(main);
        if (secondary)
            for (var h = Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_SecondaryTrayWnd", null); h != IntPtr.Zero;
                 h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null))
                list.Add(h);
        return list;
    }

    private static Native.APPBARDATA Data() => new()
    {
        cbSize = Marshal.SizeOf<Native.APPBARDATA>(),
        hWnd = Native.FindWindow("Shell_TrayWnd", null),
    };

    public static int GetState() { var d = Data(); return (int)Native.SHAppBarMessage(4, ref d); }

    /// <summary>Ana görev çubuğunun ekranın altında ayırdığı yükseklik (gizliyken de ayrılı kalır).</summary>
    public static int ReservedBottom(RECT screen)
    {
        if ((GetState() & AutoHide) != 0 || !Native.GetWindowRect(Native.FindWindow("Shell_TrayWnd", null), out var r)) return 0;
        return r.Bottom >= screen.Bottom && r.Top > screen.Top + screen.Height / 2 ? screen.Bottom - r.Top : 0;
    }

    public static void SetState(int state) { var d = Data(); d.lParam = state; Native.SHAppBarMessage(10, ref d); }

    public static void Hide(bool secondary)
    {
        foreach (var h in Windows(secondary)) Native.ShowWindow(h, Native.SW_HIDE);
    }

    public static void Show()
    {
        foreach (var h in Windows(true)) Native.ShowWindow(h, Native.SW_SHOWNA);
    }
}

/// <summary>Explorer görev çubuğunu kendiliğinden geri gösterirse (Win tuşu, bildirim) yeniden gizler. Olay güdümlüdür.</summary>
internal sealed class TaskbarGuard : IDisposable
{
    private readonly bool _secondary;
    private readonly List<IntPtr> _hooks = [];
    private readonly Native.WinEventProc _proc;
    private HashSet<IntPtr> _bars = [];

    public TaskbarGuard(bool secondary)
    {
        _secondary = secondary;
        _proc = (_, _, hwnd, obj, _, _, _) =>
        {
            if (obj == 0 && _bars.Contains(hwnd)) Native.ShowWindow(hwnd, Native.SW_HIDE);
        };
        Attach();
    }

    /// <summary>Explorer yeniden başladığında çağrılır (TaskbarCreated).</summary>
    public void Attach()
    {
        Detach();
        _bars = [.. Taskbar.Windows(_secondary)];
        foreach (var tid in _bars.Select(b => Native.GetWindowThreadProcessId(b, out _)).Distinct())
        {
            var h = Native.SetWinEventHook(Native.EVENT_OBJECT_SHOW, Native.EVENT_OBJECT_SHOW, IntPtr.Zero, _proc, 0, tid, 2);
            if (h != IntPtr.Zero) _hooks.Add(h);
        }
        Taskbar.Hide(_secondary);
    }

    private void Detach() { foreach (var h in _hooks) Native.UnhookWinEvent(h); _hooks.Clear(); }
    public void Dispose() { Detach(); _bars = []; }
}
