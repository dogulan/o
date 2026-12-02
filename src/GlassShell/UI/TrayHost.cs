using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using GlassShell.Core;
using GlassShell.Interop;

namespace GlassShell.UI;

public sealed record TrayMenuItem(string Text, Action? OnClick, bool Checked = false, bool Enabled = true)
{
    public static readonly TrayMenuItem Separator = new("-", null);
}

/// <summary>
/// Görünmez yardımcı pencere:
/// - Sistem tepsisi simgesi (Shell_NotifyIcon; WinForms yüklemeden, ek RAM yok)
/// - Global kısayol tuşları (RegisterHotKey)
/// - Pano değişiklik bildirimi (AddClipboardFormatListener)
/// - Ekran çözünürlüğü / monitör değişikliği bildirimi
/// </summary>
public sealed class TrayHost : IDisposable
{
    private const int TrayCallback = Native.WM_APP + 1;
    private const int WM_DISPLAYCHANGE = 0x007E;
    private const int WM_SETTINGCHANGE = 0x001A;

    private readonly HwndSource _source;
    private readonly uint _taskbarCreatedMsg;
    private readonly uint _shellHookMsg;
    private const int WM_POWERBROADCAST = 0x0218;
    private readonly Dictionary<int, Action> _hotkeys = new();
    private IntPtr _icon;
    private bool _iconShared;
    private bool _iconAdded;
    private int _nextHotkeyId = 1;

    public event Action? LeftClick;
    public event Action? ClipboardChanged;
    public event Action? DisplayChanged;
    /// <summary>Pencere açıldı/kapandı/öne geldi (Windows shell hook). (kod, pencere)</summary>
    public event Action<int, IntPtr>? ShellHook;
    public event Action? PowerChanged;
    /// <summary>Explorer yeniden başladı (görev çubuğu yeniden oluşturuldu).</summary>
    public event Action? TaskbarCreated;

    /// <summary>Sağ tık menüsü her açılışta yeniden oluşturulur (işaretler güncel olsun diye).</summary>
    public Func<IReadOnlyList<TrayMenuItem>>? MenuFactory { get; set; }

    public TrayHost()
    {
        // Gizli, üst düzey (message-only değil: WM_DISPLAYCHANGE yayınlarını alabilmek ve
        // menü için öne gelebilmek için) sıfır boyutlu pencere.
        var p = new HwndSourceParameters("GlassShellHost")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0, // WS_OVERLAPPED, görünmez
            ExtendedWindowStyle = Native.WS_EX_TOOLWINDOW,
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
        _taskbarCreatedMsg = Native.RegisterWindowMessage("TaskbarCreated");
        Native.AddClipboardFormatListener(_source.Handle);
        _shellHookMsg = Native.RegisterWindowMessage("SHELLHOOK");
        Interop.ShellNative.RegisterShellHookWindow(_source.Handle);
    }

    public IntPtr Handle => _source.Handle;

    // ================================================================ tepsi simgesi
    private string _tooltip = "GlassShell";

    public void ShowIcon(string tooltip)
    {
        _tooltip = tooltip;
        if (_icon == IntPtr.Zero) _icon = LoadAppIcon(out _iconShared);
        var data = NewData();
        data.uFlags = Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP;
        data.uCallbackMessage = TrayCallback;
        data.hIcon = _icon;
        data.szTip = tooltip;
        _iconAdded = Native.Shell_NotifyIcon(_iconAdded ? Native.NIM_MODIFY : Native.NIM_ADD, ref data);
        if (!_iconAdded) _iconAdded = Native.Shell_NotifyIcon(Native.NIM_ADD, ref data);
    }

    public void SetTooltip(string tooltip)
    {
        _tooltip = tooltip;
        if (!_iconAdded) return;
        var data = NewData();
        data.uFlags = Native.NIF_TIP;
        data.szTip = tooltip;
        Native.Shell_NotifyIcon(Native.NIM_MODIFY, ref data);
    }

    private Native.NOTIFYICONDATA NewData() => new()
    {
        cbSize = Marshal.SizeOf<Native.NOTIFYICONDATA>(),
        hWnd = _source.Handle,
        uID = 1,
        szTip = "",
        szInfo = "",
        szInfoTitle = "",
    };

    private static IntPtr LoadAppIcon(out bool shared)
    {
        shared = false;
        int cx = Native.GetSystemMetrics(Native.SM_CXSMICON);
        int cy = Native.GetSystemMetrics(Native.SM_CYSMICON);
        // .NET SDK, ApplicationIcon'u exe içine 32512 kimliğiyle gömer.
        IntPtr h = Native.LoadImage(Native.GetModuleHandle(null), new IntPtr(32512), 1 /*IMAGE_ICON*/, cx, cy, 0);
        if (h == IntPtr.Zero)
        {
            shared = true; // sistem simgesi (IDI_APPLICATION); DestroyIcon çağrılmamalı
            h = Native.LoadImage(IntPtr.Zero, new IntPtr(32512), 1, cx, cy, 0x8000 /*LR_SHARED*/);
        }
        return h;
    }

    private void ShowMenu()
    {
        var items = MenuFactory?.Invoke();
        if (items is not null) ShowMenu(items);
    }

    /// <summary>İmleç konumunda yerel (Windows) bir açılır menü gösterir. Dock'un sağ tık menüsü de bunu kullanır.</summary>
    public void ShowMenu(IReadOnlyList<TrayMenuItem> items)
    {
        if (items.Count == 0) return;

        IntPtr menu = Native.CreatePopupMenu();
        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (ReferenceEquals(it, TrayMenuItem.Separator) || it.Text == "-")
                {
                    Native.AppendMenu(menu, Native.MF_SEPARATOR, UIntPtr.Zero, null);
                    continue;
                }
                uint flags = Native.MF_STRING;
                if (it.Checked) flags |= Native.MF_CHECKED;
                if (!it.Enabled) flags |= Native.MF_GRAYED;
                Native.AppendMenu(menu, flags, new UIntPtr((uint)(i + 1)), it.Text);
            }

            Native.GetCursorPos(out var pt);
            // Menünün dışına tıklanınca kapanabilmesi için pencerenin önde olması gerekir.
            Native.SetForegroundWindow(_source.Handle);
            int cmd = Native.TrackPopupMenuEx(menu, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON | Native.TPM_BOTTOMALIGN,
                pt.X, pt.Y, _source.Handle, IntPtr.Zero);
            Native.PostMessage(_source.Handle, Native.WM_NULL, IntPtr.Zero, IntPtr.Zero);

            if (cmd > 0 && cmd <= items.Count)
                items[cmd - 1].OnClick?.Invoke();
        }
        finally
        {
            Native.DestroyMenu(menu);
        }
    }

    // ================================================================ kısayollar
    /// <summary>"Ctrl+Alt+N" gibi bir kısayol kaydeder. Başka uygulama kullanıyorsa false döner.</summary>
    public bool RegisterHotkey(string text, Action action)
    {
        if (!Ui.TryParseHotkey(text, out uint mods, out uint vk)) return false;
        int id = _nextHotkeyId++;
        if (!Native.RegisterHotKey(_source.Handle, id, mods | Native.MOD_NOREPEAT, vk))
        {
            Log.Info($"Kısayol kaydedilemedi (başka bir uygulama kullanıyor olabilir): {text}");
            return false;
        }
        _hotkeys[id] = action;
        return true;
    }

    public void UnregisterAllHotkeys()
    {
        foreach (var id in _hotkeys.Keys)
            Native.UnregisterHotKey(_source.Handle, id);
        _hotkeys.Clear();
    }

    // ================================================================ mesajlar
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case TrayCallback:
                int mouse = lParam.ToInt32() & 0xFFFF;
                if (mouse == Native.WM_LBUTTONUP) LeftClick?.Invoke();
                else if (mouse is Native.WM_RBUTTONUP or Native.WM_CONTEXTMENU) ShowMenu();
                handled = true;
                break;

            case Native.WM_HOTKEY:
                if (_hotkeys.TryGetValue(wParam.ToInt32(), out var action)) action();
                handled = true;
                break;

            case Native.WM_CLIPBOARDUPDATE:
                ClipboardChanged?.Invoke();
                break;

            case WM_DISPLAYCHANGE:
                DisplayChanged?.Invoke();
                break;

            case WM_POWERBROADCAST:
                PowerChanged?.Invoke();
                break;

            case WM_SETTINGCHANGE:
                // Görev çubuğu boyutu / çalışma alanı değişmiş olabilir
                if (wParam.ToInt32() == 0x002F /*SPI_SETWORKAREA*/) DisplayChanged?.Invoke();
                break;

            default:
                if (msg == (int)_shellHookMsg && _shellHookMsg != 0)
                {
                    ShellHook?.Invoke(wParam.ToInt32() & 0xFFFF, lParam);
                }
                else if (msg == (int)_taskbarCreatedMsg)
                {
                    // Explorer yeniden başladı: simgeyi tekrar ekle
                    _iconAdded = false;
                    ShowIcon(_tooltip);
                    TaskbarCreated?.Invoke();
                }
                break;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAllHotkeys();
        Native.RemoveClipboardFormatListener(_source.Handle);
        Interop.ShellNative.DeregisterShellHookWindow(_source.Handle);
        if (_iconAdded)
        {
            var data = NewData();
            Native.Shell_NotifyIcon(Native.NIM_DELETE, ref data);
            _iconAdded = false;
        }
        if (_icon != IntPtr.Zero)
        {
            if (!_iconShared) Native.DestroyIcon(_icon);
            _icon = IntPtr.Zero;
        }
        _source.Dispose();
    }
}
