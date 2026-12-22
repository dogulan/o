using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using MacMode.Core;
using MacMode.Interop;

namespace MacMode.UI;

/// <summary>
/// Odağı çalmayan cam panel/menü. Altındaki uygulama etkin kaldığı için "Kopyala" gibi menü komutları
/// doğru pencereye gider. Dışarı tıklanınca kapanır; bunun için fare kancası değil, neredeyse saydam
/// bir yakalama penceresi kullanılır.
/// </summary>
internal class Popover : ShellWindow
{
    public const double Pad = 30; // gölge payı
    public const double Edge = 6;
    private static readonly ClickCatcher Catcher = new();

    public static Popover? Current { get; private set; }
    public static object? CurrentOwner { get; private set; }
    /// <summary>Menü çubukları yakalama penceresinin üstünde kalmalı (açıkken menüler arasında gezinmek için).</summary>
    public static Func<IEnumerable<IntPtr>> KeepAbove { get; set; } = () => [];
    public static event Action? CurrentChanged;

    private readonly double _radius;
    protected MonitorInfo Monitor { get; private set; } = null!;

    public Popover(double radius) : base(activatable: false, perPixelAlpha: true) => _radius = radius;

    /// <param name="anchorX">Panelin sol (ya da alignRight ise sağ) kenarı, ekran pikseli.</param>
    /// <param name="anchorY">Panelin üst (ya da above ise alt) kenarı.</param>
    public void Open(MonitorInfo m, object owner, FrameworkElement body, int anchorX, int anchorY, bool alignRight = false, bool above = false, bool center = false)
    {
        CloseCurrent();
        Monitor = m;
        System.Windows.Documents.TextElement.SetFontFamily(body, Theme.Font); // ölçüm pencereye eklenmeden yapılıyor
        body.UseLayoutRounding = true;
        body.Measure(new Size(double.PositiveInfinity, Math.Max(120, m.HeightDip - 60)));
        int w = m.Px(body.DesiredSize.Width), h = m.Px(body.DesiredSize.Height), e = m.Px(Edge);
        var x = center ? anchorX - w / 2 : alignRight ? anchorX - w : anchorX;
        var y = above ? anchorY - h : anchorY;
        x = Math.Clamp(x, m.Bounds.Left + e, Math.Max(m.Bounds.Left + e, m.Bounds.Right - w - e));
        y = Math.Clamp(y, m.Bounds.Top, Math.Max(m.Bounds.Top, m.Bounds.Bottom - h - e));

        var panel = Ui.GlassPanel(Glass.Capture(new RECT(x, y, x + w, y + h)), _radius, body);
        panel.Margin = new Thickness(Pad);
        panel.Opacity = 0;
        Content = panel;
        var p = m.Px(Pad);
        Place(new RECT(x - p, y - p, x + w + p, y + h + p));

        Current = this;
        CurrentOwner = owner;
        Catcher.Show();
        foreach (var k in KeepAbove()) Native.SetWindowPos(k, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        Show();
        Native.SetWindowPos(Hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        Hotkeys.PushKeys(OnKey);
        Frames.Run(90, t => panel.Opacity = t);
        CurrentChanged?.Invoke();
    }

    protected virtual void OnKey(int vk) { if (vk == 0x1B) CloseCurrent(); }

    public static void CloseCurrent()
    {
        if (Current is not { } c) return;
        Current = null;
        CurrentOwner = null;
        Catcher.Hide();
        Hotkeys.PopKeys();
        c.Close();
        CurrentChanged?.Invoke();
    }

    public static void Shutdown() { CloseCurrent(); Catcher.Dispose(); }
}

/// <summary>Tüm ekranları kaplayan, alfa=1 (gözle görünmez) yerel pencere. Bellek arabelleği tutmaz.</summary>
internal sealed class ClickCatcher : IDisposable
{
    private const string Class = "MacModeCatcher";
    private readonly Native.WndProc _proc;
    private IntPtr _hwnd;

    public ClickCatcher() => _proc = WndProc;

    private IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        if (msg is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN or Native.WM_MBUTTONDOWN)
        {
            Application.Current?.Dispatcher.BeginInvoke(Popover.CloseCurrent);
            return 0;
        }
        return msg == Native.WM_MOUSEACTIVATE ? 3 : Native.DefWindowProc(h, msg, w, l);
    }

    public void Show()
    {
        if (_hwnd == IntPtr.Zero)
        {
            var inst = Native.GetModuleHandle(null);
            var wc = new Native.WNDCLASS { lpfnWndProc = _proc, hInstance = inst, lpszClassName = Class };
            Native.RegisterClass(ref wc);
            _hwnd = Native.CreateWindowEx((uint)(Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST), Class, null, 0x80000000, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
            Native.SetLayeredWindowAttributes(_hwnd, 0, 1, 2);
        }
        // Sanal masaüstünün tamamı: SM_X/Y/CX/CYVIRTUALSCREEN
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, Native.GetSystemMetrics(76), Native.GetSystemMetrics(77), Native.GetSystemMetrics(78), Native.GetSystemMetrics(79), Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
    }

    public void Hide() { if (_hwnd != IntPtr.Zero) Native.ShowWindow(_hwnd, Native.SW_HIDE); }
    public void Dispose() { if (_hwnd != IntPtr.Zero) Native.DestroyWindow(_hwnd); _hwnd = IntPtr.Zero; }
}

/// <summary>RegisterHotKey sarmalayıcısı; klavye kancası kullanılmaz.</summary>
internal static class Hotkeys
{
    private static HwndSource? _source;
    private static readonly Dictionary<int, Action> Actions = [];
    private static readonly Dictionary<uint, int> Named = [];
    private static int _next = 100;
    private static List<int>? _keys;

    private static IntPtr Hwnd
    {
        get
        {
            if (_source != null) return _source.Handle;
            _source = new HwndSource(new HwndSourceParameters("MacModeHotkeys") { ParentWindow = -3, WindowStyle = 0 });
            _source.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == Native.WM_HOTKEY && Actions.TryGetValue((int)w, out var a)) { handled = true; a(); }
                return IntPtr.Zero;
            });
            return _source.Handle;
        }
    }

    public static bool Register(uint mods, uint vk, Action a)
    {
        var id = Add(mods, vk, a);
        if (id != 0) Named[vk] = id;
        return id != 0;
    }

    public static void Unregister(uint vk)
    {
        if (!Named.Remove(vk, out var id)) return;
        Native.UnregisterHotKey(Hwnd, id);
        Actions.Remove(id);
    }

    private static int Add(uint mods, uint vk, Action a)
    {
        var id = _next++;
        if (!Native.RegisterHotKey(Hwnd, id, mods, vk)) return 0;
        Actions[id] = a;
        return id;
    }

    /// <summary>Menü açıkken Esc, Enter ve ok tuşları geçici olarak menüye yönlendirilir.</summary>
    public static void PushKeys(Action<int> handler)
    {
        PopKeys();
        _keys = [];
        foreach (var vk in new[] { 0x1B, 0x0D, 0x25, 0x26, 0x27, 0x28 })
            if (Add(0, (uint)vk, () => handler(vk)) is var id && id != 0) _keys.Add(id);
    }

    public static void PopKeys()
    {
        if (_keys == null) return;
        foreach (var id in _keys) { Native.UnregisterHotKey(Hwnd, id); Actions.Remove(id); }
        _keys = null;
    }

    public static void Shutdown()
    {
        if (_source == null) return;
        foreach (var id in Actions.Keys) Native.UnregisterHotKey(_source.Handle, id);
        Actions.Clear();
        _source.Dispose();
        _source = null;
    }
}
