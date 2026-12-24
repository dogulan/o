using System.IO;
using System.Runtime.InteropServices;
using MacMode.Core;
using MacMode.Interop;
using Microsoft.Win32;

namespace MacMode.Sys;

/// <summary>
/// "Hiçbir iz bırakma" güvencesi. Kural: önce yedek diske yazılır, sonra değişiklik yapılır.
/// session.json diskte olduğu sürece geri alınacak bir şey vardır. WPF'e bağımlı değildir;
/// ana süreç, bekçi süreç ve oturum açılışı (RunOnce) aynı kodu kullanır.
/// </summary>
internal static class SystemState
{
    private const string RunOnce = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    private const string RunOnceName = "MacModeRestore";

    public static bool Pending => File.Exists(AppPaths.Session);

    public static SessionSnapshot Begin(Settings settings)
    {
        using var _ = Lock();
        if (Pending) RestoreCore(null); // önceki oturum çökmüş: değiştirilmiş hâli "özgün" sanma

        var snap = new SessionSnapshot { OwnerPid = Environment.ProcessId, TaskbarState = Taskbar.GetState(), Windows = WindowLayout.Capture() };
        if (settings.ChangeWallpaper) WallpaperController.Capture(snap);
        if (settings.SystemSounds) SoundController.Capture(snap);
        snap.Cursors = settings.ChangeCursors;
        AtomicFile.Write(AppPaths.Session, snap.ToJson()); // başarısızsa istisna: hiçbir şey değiştirilmez

        ArmRunOnce();
        return snap;
    }

    /// <summary>Elektrik kesilirse sonraki oturum açılışında Windows'u geri getirecek tek seferlik kayıt. Silinmişse yeniden yazar.</summary>
    public static void ArmRunOnce() => Log.Try("RunOnce", () =>
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunOnce);
        if (Pending && k.GetValue(RunOnceName) == null) k.SetValue(RunOnceName, $"\"{AppPaths.Exe}\" --restore");
    });

    /// <summary>Açık oturumun yedeğini genişletir (ör. ayar Mac Mode açıkken değişince). Oturum bizim değilse dokunmaz.</summary>
    public static bool Update(Action<SessionSnapshot> edit)
    {
        using var _ = Lock();
        if (SessionSnapshot.TryLoad(AppPaths.Session) is not { } s || s.OwnerPid != Environment.ProcessId) return false;
        edit(s);
        AtomicFile.Write(AppPaths.Session, s.ToJson());
        return true;
    }

    /// <summary>Oturum sürerken tek tek özellikleri Windows hâline döndürür (ayarlardan kapatılınca). Yedek silinmez.</summary>
    public static void Revert(bool wallpaper, bool cursors, bool sounds)
    {
        using var _ = Lock();
        if (SessionSnapshot.TryLoad(AppPaths.Session) is not { } s) return;
        if (cursors) Log.Try("İmleçler", CursorController.Restore);
        if (wallpaper) LiveWallpaper.Show(s.HiddenWindows);
        if (wallpaper && s.Wallpaper is { } w) Log.Try("Duvar kağıdı", () => WallpaperController.Restore(w));
        foreach (var r in s.Registry.Where(r => r.Key.StartsWith("AppEvents", StringComparison.OrdinalIgnoreCase) ? sounds : wallpaper)) Log.Try("Kayıt: " + r.Key, () => RegistryBackup.Restore(r));
    }

    /// <param name="onlyOwner">Verilirse yalnızca bu sürecin açtığı oturum geri alınır.</param>
    /// <param name="planned">Pencere yerleri belirlenince çağrılır; ayrılan ekran alanı ancak bundan sonra boşaltılmalıdır.</param>
    public static void Restore(int? onlyOwner = null, Action? planned = null)
    {
        using var _ = Lock();
        try { RestoreCore(onlyOwner, planned); }
        finally { planned?.Invoke(); }
    }

    private static void RestoreCore(int? onlyOwner, Action? planned = null)
    {
        if (!Pending)
        {
            if (planned != null) Taskbar.Show(); // kapanırken yedek yoksa bile görev çubuğu gizli kalmasın
            return;
        }
        var snap = SessionSnapshot.TryLoad(AppPaths.Session);
        if (onlyOwner != null && snap != null && snap.OwnerPid != onlyOwner) return;

        List<(IntPtr, int[])> windows = [];
        if (snap != null) Log.Try("Pencere konumları", () => windows = WindowLayout.Plan(snap.Windows, snap.ReservedPixels));
        planned?.Invoke();

        // Sıra önemli: kullanıcı önce görev çubuğunu görmeli.
        Log.Try("Görev çubuğu durumu", () => { if (snap != null) Taskbar.SetState(snap.TaskbarState); });
        Log.Try("Görev çubuğu", Taskbar.Show);
        Log.Try("İmleçler", () => { if (snap?.Cursors != false) CursorController.Restore(); });
        if (snap?.HiddenWindows is { Count: > 0 } live) Log.Try("Hareketli duvar kağıdı", () => LiveWallpaper.Show(live));
        if (snap?.Wallpaper is { } w) Log.Try("Duvar kağıdı", () => WallpaperController.Restore(w));
        foreach (var r in snap?.Registry ?? []) Log.Try("Kayıt: " + r.Key, () => RegistryBackup.Restore(r));

        Log.Try("Pencere konumları", () => WindowLayout.Hold(windows));
        Log.Try("RunOnce", () => { using var k = Registry.CurrentUser.OpenSubKey(RunOnce, true); k?.DeleteValue(RunOnceName, false); });
        Log.Try("Oturum dosyası", () => File.Delete(AppPaths.Session));
        Log.Info("Windows geri yüklendi");
    }

    private static IDisposable Lock()
    {
        var m = new Mutex(false, @"Local\MacMode.State");
        try { m.WaitOne(TimeSpan.FromSeconds(10)); } catch (AbandonedMutexException) { }
        return new Releaser(m);
    }

    private sealed class Releaser(Mutex m) : IDisposable
    {
        public void Dispose() { try { m.ReleaseMutex(); } catch (ApplicationException) { } m.Dispose(); }
    }
}

/// <summary>Ekran kenarında yer ayırır; büyütülen pencereler menü çubuğunun/Dock'un altına girmez.</summary>
internal sealed class AppBar : IDisposable
{
    public const uint CallbackMessage = Native.WM_APP + 1;
    private readonly IntPtr _hwnd;
    private readonly uint _edge;
    private readonly RECT _monitor;
    private readonly int _size;
    private RECT _last;

    /// <param name="edge">1 = üst, 3 = alt</param>
    public AppBar(IntPtr hwnd, uint edge, RECT monitor, int size)
    {
        (_hwnd, _edge, _monitor, _size) = (hwnd, edge, monitor, size);
        var d = Data();
        d.uCallbackMessage = CallbackMessage;
        Native.SHAppBarMessage(0, ref d); // ABM_NEW
        Reposition();
    }

    private Native.APPBARDATA Data() => new() { cbSize = Marshal.SizeOf<Native.APPBARDATA>(), hWnd = _hwnd, uEdge = _edge };

    public void Reposition()
    {
        var d = Data();
        d.rc = _monitor;
        Pin(ref d);
        Native.SHAppBarMessage(2, ref d); // ABM_QUERYPOS
        Pin(ref d);
        if (d.rc.SameAs(_last)) return;
        Native.SHAppBarMessage(3, ref d); // ABM_SETPOS
        _last = d.rc;
    }

    private void Pin(ref Native.APPBARDATA d)
    {
        if (_edge == 1) d.rc.Bottom = d.rc.Top + _size; else d.rc.Top = d.rc.Bottom - _size;
    }

    public void Dispose() { var d = Data(); Native.SHAppBarMessage(1, ref d); } // ABM_REMOVE
}
