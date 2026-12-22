using System.Runtime.InteropServices;
using System.Windows.Threading;
using MacMode.Core;
using MacMode.Interop;
using MacMode.UI;

namespace MacMode.Sys;

/// <summary>
/// Win, Alt+Tab, Win+Tab ve ses tuşlarını macOS karşılıklarına yönlendirir. Klavye kancası kendi iş parçacığında çalışır,
/// başka süreçlere kod yüklemez, hiçbir tuşu kaydetmez ve süreç kapandığı anda kendiliğinden yok olur.
/// Tam ekran oyunda tamamen kaldırılır.
/// </summary>
internal sealed class KeyHook : IDisposable
{
    private const uint Quit = Native.WM_APP + 50, Mask = 0xE8, LWin = 0x5B, RWin = 0x5C, Tab = 9, Esc = 0x1B;
    /// <summary>Öne geçme hakkı almak için kendimize yolladığımız, klavyelerde bulunmayan tuş.</summary>
    private const uint Wake = 0x97;
    private static readonly IntPtr Mine = 0x4D41434D;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly Native.KeyboardProc _proc;
    private uint _thread;
    private bool _winAlone, _winDown, _switching;
    private Action? _wake;

    // Hangi tuşlar üstlenilsin
    public volatile bool StartKey, AltTab, WinTab, Volume;

    public Action? OnStart, OnMission, OnSameApp;
    /// <summary>Uygulama değiştirici: ilk çağrı açar, sonrakiler ilerletir (−1 geri).</summary>
    public Action<int>? OnSwitch;
    public Action<bool>? OnSwitchEnd;
    /// <summary>+1 aç, −1 kıs, 0 sustur</summary>
    public Action<int>? OnVolume;

    public KeyHook()
    {
        _proc = Hook;
        // Bu sırada kullanıcı Ctrl ya da Win tuşunu hâlâ basılı tutuyor olabilir
        foreach (var held in new[] { 0u, Native.MOD_CONTROL, Native.MOD_WIN }) Hotkeys.Register(held | Native.MOD_NOREPEAT, Wake, RunWake);
    }

    private void RunWake() { var w = _wake; _wake = null; w?.Invoke(); }

    public bool Active => _thread != 0;

    public void Start()
    {
        if (_thread != 0) return;
        using var ready = new ManualResetEventSlim();
        new Thread(() =>
        {
            var h = Native.SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, _proc, Native.GetModuleHandle(null), 0);
            _thread = h == IntPtr.Zero ? 0 : Native.GetCurrentThreadId();
            ready.Set();
            if (h == IntPtr.Zero) { Log.Info("Klavye yönlendirme açılamadı"); return; }
            while (Native.GetMessage(out var m, IntPtr.Zero, 0, 0) > 0 && m.message != Quit) { }
            Native.UnhookWindowsHookEx(h);
        }) { IsBackground = true, Name = "Klavye", Priority = ThreadPriority.Highest }.Start();
        ready.Wait(1000);
    }

    public void Stop()
    {
        if (_thread != 0) Native.PostThreadMessage(_thread, Quit, 0, 0);
        _thread = 0;
        _winDown = _winAlone = _switching = false;
    }

    private static bool Down(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;

    private void Post(Action? a) { if (a != null) _ui.BeginInvoke(DispatcherPriority.Send, a); }

    /// <summary>Pencere açan işlemler: Windows öne geçme hakkını yalnızca bir kısayola yanıt veren sürece tanır.</summary>
    private void PostWithFocus(Action? a) => _ui.BeginInvoke(DispatcherPriority.Send, async () =>
    {
        _wake = a;
        Send((Wake, false), (Wake, true));
        await Task.Delay(120);
        RunWake(); // kısayol ulaşmadıysa yine de aç
    });

    private static void Send(params (uint Vk, bool Up)[] keys)
    {
        var i = keys.Select(k => new Native.INPUT { type = 1, ki = new Native.KEYBDINPUT { wVk = (ushort)k.Vk, dwFlags = (k.Up ? 2u : 0) | (k.Vk is LWin or RWin ? 1u : 0), dwExtraInfo = Mine } }).ToArray();
        Native.SendInput((uint)i.Length, i, Marshal.SizeOf<Native.INPUT>());
    }

    private IntPtr Hook(int code, IntPtr w, ref Native.KBDLLHOOKSTRUCT k) =>
        code == 0 && k.dwExtraInfo != Mine && Handle(k.vkCode, k.scanCode, up: (k.flags & 0x80) != 0, alt: (k.flags & 0x20) != 0) ? 1 : Native.CallNextHookEx(IntPtr.Zero, code, w, ref k);

    /// <returns>true: tuş Windows'a iletilmez</returns>
    private bool Handle(uint vk, uint scan, bool up, bool alt)
    {
        if (vk is LWin or RWin)
        {
            if (!up)
            {
                if (!_winDown || !Down((int)vk)) _winAlone = !alt && !Down(0x11) && !Down(0x10);
                _winDown = true;
                return false;
            }
            _winDown = false;
            if (!_winAlone || !StartKey) return false;
            // Araya boş bir tuş girince Windows bunu "Win + bir şey" sayar ve Başlat'ı açmaz
            Send((Mask, false), (Mask, true), (vk, true));
            PostWithFocus(OnStart);
            return true;
        }
        if (!up) _winAlone = false;
        // Kilit ekranı (Win+L) ya da yönetici penceresi, tuşun bırakıldığını bizden gizler: gerçek duruma bak
        if (_winDown && !Down((int)LWin) && !Down((int)RWin)) _winDown = false;
        if (_switching && !alt && !Down(0x12) && vk is not (0x12 or 0xA4 or 0xA5)) { _switching = false; Post(() => OnSwitchEnd?.Invoke(false)); }

        if (_switching)
        {
            if (vk is 0x12 or 0xA4 or 0xA5 && up)
            {
                _switching = false;
                Send((Mask, false), (Mask, true), (vk, true)); // yalnız Alt'a basılmış gibi olup uygulamanın menüsü açılmasın
                Post(() => OnSwitchEnd?.Invoke(true));
                return true;
            }
            var step = vk switch { Tab => Down(0x10) ? -1 : 1, 0x27 or 0x28 => 1, 0x25 or 0x26 => -1, _ => 0 };
            if (step != 0) { if (!up) Post(() => OnSwitch?.Invoke(step)); return true; }
            if (vk == Esc) { if (!up) { _switching = false; Post(() => OnSwitchEnd?.Invoke(false)); } return true; }
            return false;
        }

        if (up) return false;
        switch (vk)
        {
            case Tab when alt && AltTab && !Down(0x11) && !_winDown:
                _switching = true;
                var first = Down(0x10) ? -1 : 1;
                Post(() => OnSwitch?.Invoke(first));
                return true;
            case Tab when _winDown && WinTab && !alt && !Down(0x11):
                Send((Mask, false), (Mask, true));
                PostWithFocus(OnMission);
                return true;
            case Esc when StartKey && Down(0x11) && !Down(0x10) && !alt: // Ctrl+Esc de Başlat'ı açar
                PostWithFocus(OnStart);
                return true;
            case 0xAD or 0xAE or 0xAF when Volume:
                Post(() => OnVolume?.Invoke(vk == 0xAF ? 1 : vk == 0xAE ? -1 : 0));
                return true;
        }
        if (scan == 0x29 && alt && AltTab && !Down(0x11)) { Post(OnSameApp); return true; } // Tab'ın üstündeki tuş: aynı uygulamanın pencereleri
        return false;
    }

    public void Dispose() => Stop();
}
