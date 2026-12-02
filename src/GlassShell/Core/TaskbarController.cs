using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using GlassShell.Interop;

namespace GlassShell.Core;

/// <summary>
/// Windows'un kendi görev çubuğunu explorer.exe'ye dokunmadan gizler; Dock onun yerini alır.
///
/// ÖNEMLİ TASARIM KARARI: Görev çubuğunun "otomatik gizle" ayarı DEĞİŞTİRİLMEZ ve ekranda yer
/// ayrılmaz (AppBar yok). Sadece görev çubuğu penceresi gizlenir. Böylece Windows'un çalışma
/// alanı (maksimize pencerelerin bittiği yer) hiç değişmez:
///  - masaüstü simgeleri yeniden dizilmez (v0.2'deki "simgeler dağılıyor" hatası),
///  - fare ekranın altına gidince orijinal görev çubuğu açılmaz,
///  - Dock, görev çubuğunun boşalttığı şeride oturur.
///
/// Güvenlik: Durum diske yazılır (taskbar-state.json). GlassShell çökse bile bir sonraki
/// açılışta, Acil Çıkış'ta veya "GlassShell.exe --restore-taskbar" ile görev çubuğu geri gelir.
/// </summary>
public static class TaskbarController
{
    private sealed record SavedState(bool OriginalAutoHide);

    private static string StateFile => Path.Combine(SettingsService.Folder, "taskbar-state.json");

    private static TaskbarMode _mode = TaskbarMode.Untouched;

    // "Tamamen gizle": Explorer görev çubuğunu tekrar gösterirse anında yakalayıp gizlemek için
    // yalnızca explorer.exe'nin "pencere gösterildi" olaylarını dinleyen kanca (olay tabanlı, yoklama yok).
    private static IntPtr _showHook;
    private static readonly Native.WinEventProc ShowHookProc = OnExplorerWindowShown;
    private const uint EVENT_OBJECT_SHOW = 0x8002;

    public static TaskbarMode CurrentMode => _mode;

    /// <summary>Görev çubuğunu istenen moda al.</summary>
    public static void Apply(TaskbarMode mode)
    {
        try
        {
            if (mode == TaskbarMode.Untouched)
            {
                Restore();
                return;
            }

            if (!File.Exists(StateFile))
            {
                Directory.CreateDirectory(SettingsService.Folder);
                File.WriteAllText(StateFile, JsonSerializer.Serialize(new SavedState(IsAutoHide())));
                Log.Info("Görev çubuğunun orijinal durumu kaydedildi");
            }

            _mode = TaskbarMode.Hidden; // eski "AutoHide" değeri de gizle olarak ele alınır
            SetTraysVisible(false);
            InstallShowHook();
        }
        catch (Exception ex)
        {
            Log.Error("Görev çubuğu ayarlanamadı", ex);
        }
    }

    /// <summary>Görev çubuğunu GlassShell'den önceki hâline döndür. Değişiklik yapılmadıysa hiçbir şey yapmaz.</summary>
    public static void Restore()
    {
        _mode = TaskbarMode.Untouched;
        RemoveShowHook();
        try
        {
            if (!File.Exists(StateFile)) return;
            var saved = JsonSerializer.Deserialize<SavedState>(File.ReadAllText(StateFile));
            SetTraysVisible(true);
            // v0.2.x otomatik gizlemeyi açmıştı; kullanıcının orijinal ayarı farklıysa geri al.
            bool original = saved?.OriginalAutoHide ?? false;
            if (IsAutoHide() != original) SetAutoHide(original);
            File.Delete(StateFile);
            // Uygulamalardan tepsi simgelerini Explorer'a yeniden eklemelerini iste (GlassShell'in
            // tepsisi düzgün kapanmadıysa simgeler kaybolmasın).
            Native.PostMessage(new IntPtr(0xFFFF) /*HWND_BROADCAST*/, (int)Native.RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero);
            Log.Info("Görev çubuğu orijinal hâline döndürüldü");
        }
        catch (Exception ex)
        {
            Log.Error("Görev çubuğu geri yüklenemedi", ex);
            SetTraysVisible(true);
        }
    }

    /// <summary>
    /// "Tamamen gizle" modunda Explorer görev çubuğunu kendiliğinden geri gösterirse (ör. ekran
    /// değişikliği) tekrar gizler. Oyun modu kontrol döngüsünden seyrek çağrılır; maliyeti iki sistem çağrısı.
    /// </summary>
    public static void Enforce()
    {
        if (_mode != TaskbarMode.Hidden) return;
        IntPtr tray = ExplorerTray();
        if (tray != IntPtr.Zero && Native.IsWindowVisible(tray))
        {
            Log.Info("Explorer görev çubuğunu yeniden göstermiş; tekrar gizleniyor");
            SetTraysVisible(false);
        }
    }

    /// <summary>Dock'un görev çubuğunun şeridine oturması gerekiyor mu?</summary>
    public static bool IsHidden => _mode == TaskbarMode.Hidden;

    /// <summary>Masaüstü (simgeler ve görev çubuğu) yüklendi mi? Oturum açılışında beklemek için.</summary>
    public static bool IsShellReady()
    {
        if (ExplorerTray() == IntPtr.Zero) return false;
        IntPtr defView = ShellNative.FindWindowEx(ShellNative.FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null);
        IntPtr w = IntPtr.Zero;
        while (defView == IntPtr.Zero && (w = ShellNative.FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
            defView = ShellNative.FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null);
        return defView != IntPtr.Zero;
    }

    /// <summary>Explorer'ın gecikmeli tepkilerine karşı 0,5 / 1,5 / 4 sn sonra tekrar kontrol et.</summary>
    public static void EnforceSoon()
    {
        foreach (int ms in new[] { 500, 1500, 4000 })
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (_, _) => { t.Stop(); Enforce(); };
            t.Start();
        }
    }

    /// <summary>Explorer yeniden başladığında (TaskbarCreated) ayarı yeniden uygula.</summary>
    public static void Reapply()
    {
        if (_mode != TaskbarMode.Untouched) Apply(_mode);
    }

    private static void InstallShowHook()
    {
        RemoveShowHook(); // Explorer yeniden başladıysa PID değişmiştir
        IntPtr tray = ExplorerTray();
        if (tray == IntPtr.Zero) return;
        Native.GetWindowThreadProcessId(tray, out uint pid);
        _showHook = Native.SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, IntPtr.Zero, ShowHookProc, pid, 0, Native.WINEVENT_OUTOFCONTEXT);
    }

    private static void RemoveShowHook()
    {
        if (_showHook == IntPtr.Zero) return;
        Native.UnhookWinEvent(_showHook);
        _showHook = IntPtr.Zero;
    }

    private static void OnExplorerWindowShown(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || _mode != TaskbarMode.Hidden) return;
        string cls = Native.GetClassName(hwnd);
        if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
            ShellNative.ShowWindow(hwnd, ShellNative.SW_HIDE);
    }

    // ---------------------------------------------------------------- alt seviye
    private static bool IsAutoHide()
    {
        var d = ShellNative.NewAppBarData(ExplorerTray());
        return ((long)ShellNative.SHAppBarMessage(ShellNative.ABM_GETSTATE, ref d).ToUInt64() & ShellNative.ABS_AUTOHIDE) != 0;
    }

    private static void SetAutoHide(bool on)
    {
        var d = ShellNative.NewAppBarData(ExplorerTray());
        d.lParam = new IntPtr(on ? ShellNative.ABS_AUTOHIDE : ShellNative.ABS_ALWAYSONTOP);
        ShellNative.SHAppBarMessage(ShellNative.ABM_SETSTATE, ref d);
    }

    private static void SetTraysVisible(bool visible)
    {
        foreach (var h in TrayWindows())
            ShellNative.ShowWindow(h, visible ? ShellNative.SW_SHOWNA : ShellNative.SW_HIDE);
    }

    /// <summary>
    /// Explorer'ın görev çubuğu penceresi. Dikkat: GlassShell'in tepsi servisi de "Shell_TrayWnd"
    /// sınıfında bir pencere açar (uygulamaların tepsi simgelerini almak için); onu atla.
    /// </summary>
    public static IntPtr ExplorerTray()
    {
        IntPtr h = IntPtr.Zero, fallback = IntPtr.Zero;
        while ((h = ShellNative.FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero)
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            if (pid == (uint)Environment.ProcessId) continue;
            string path = ShellNative.GetProcessPath(pid) ?? "";
            if (path.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase)) return h;
            if (fallback == IntPtr.Zero && !path.EndsWith(@"\GlassShell.exe", StringComparison.OrdinalIgnoreCase)) fallback = h;
        }
        return fallback;
    }

    private static IEnumerable<IntPtr> TrayWindows()
    {
        IntPtr main = ExplorerTray();
        if (main != IntPtr.Zero) yield return main;
        IntPtr h = IntPtr.Zero;
        while ((h = ShellNative.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            yield return h;
    }
}
