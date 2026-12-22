using MacMode.Core;
using MacMode.Interop;

namespace MacMode.Sys;

/// <summary>
/// Ctrl+Shift+Alt+W kendi iş parçacığında dinlenir: arayüz donsa bile çalışır.
/// Arayüz 1,2 sn içinde kapanmazsa Windows doğrudan geri yüklenir ve süreç sonlandırılır.
/// </summary>
internal sealed class Emergency
{
    private readonly Action _graceful;
    private readonly ManualResetEventSlim _exited = new();
    private readonly EventWaitHandle _signal;
    private int _requested;
    public bool HotkeyAvailable { get; private set; }

    public Emergency(Action graceful)
    {
        _graceful = graceful;
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\MacMode.Exit");
        ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => Request("ikinci örnek"), null, -1, false);
        using var ready = new ManualResetEventSlim();
        new Thread(() =>
        {
            // HWND_MESSAGE: görünmez, yalnızca mesaj alan pencere
            var hwnd = Native.CreateWindowEx(0, "Static", null, 0, 0, 0, 0, 0, -3, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            HotkeyAvailable = Native.RegisterHotKey(hwnd, 1, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_ALT | Native.MOD_NOREPEAT, 'W');
            ready.Set();
            while (Native.GetMessage(out var m, IntPtr.Zero, 0, 0) > 0)
                if (m.message == Native.WM_HOTKEY) Request("Ctrl+Shift+Alt+W");
        }) { IsBackground = true, Name = "Acil çıkış", Priority = ThreadPriority.AboveNormal }.Start();
        ready.Wait(2000);
        if (!HotkeyAvailable) Log.Info("UYARI: Ctrl+Shift+Alt+W başka bir uygulama tarafından kullanılıyor");
    }

    public void Request(string reason)
    {
        if (Interlocked.Exchange(ref _requested, 1) != 0) return;
        Log.Info("Çıkış istendi: " + reason);
        new Thread(() =>
        {
            _graceful();
            if (_exited.Wait(1200)) return;
            Log.Info("Arayüz zamanında kapanmadı; doğrudan geri yükleniyor");
            SystemState.Restore();
            Native.TerminateProcess(Native.GetCurrentProcess(), 1);
        }) { IsBackground = true }.Start();
    }

    /// <summary>Geri yükleme bitti; zor kapatmaya gerek yok.</summary>
    public void MarkExited() => _exited.Set();
}
