using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using GlassShell.Interop;

namespace GlassShell.Core;

/// <summary>
/// Masaüstü simge konumlarını korur.
///
/// Dock ekranda yer ayırdığında veya Windows görev çubuğu gizlendiğinde/geri geldiğinde
/// Windows'un "çalışma alanı" değişir ve Explorer masaüstü simgelerini yeniden dizebilir.
/// Bu sınıf değişiklikten hemen önce her simgenin konumunu okur, değişiklikten sonra
/// (Explorer yeniden dizmeyi bitirince) simgeleri aynı yerlerine geri koyar.
///
/// Masaüstü, Explorer sürecindeki bir ListView'dır; konumlar o sürecin belleğinden
/// okunur (VirtualAllocEx/ReadProcessMemory). Yazma için uzak bellek gerekmez.
/// </summary>
public static class DesktopIcons
{
    private const int LVM_FIRST = 0x1000;
    private const int LVM_GETITEMCOUNT = LVM_FIRST + 4;
    private const int LVM_SETITEMPOSITION = LVM_FIRST + 15;
    private const int LVM_GETITEMPOSITION = LVM_FIRST + 16;

    private const uint PROCESS_VM_OPERATION = 0x0008, PROCESS_VM_READ = 0x0010, PROCESS_VM_WRITE = 0x0020;
    private const uint MEM_COMMIT = 0x1000, MEM_RESERVE = 0x2000, MEM_RELEASE = 0x8000, PAGE_READWRITE = 0x04;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(IntPtr proc, IntPtr addr, UIntPtr size, uint type, uint protect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFreeEx(IntPtr proc, IntPtr addr, UIntPtr size, uint type);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr proc, IntPtr addr, out Native.POINT buffer, UIntPtr size, out UIntPtr read);

    private static Native.POINT[]? _snapshot;
    private static DispatcherTimer? _restoreTimer;
    private static int _restorePasses;

    /// <summary>Çalışma alanını değiştirecek bir işlemden ÖNCE çağırın. İç içe çağrılar ilk anlık görüntüyü korur.</summary>
    public static void Snapshot()
    {
        if (_snapshot is not null && _restoreTimer?.IsEnabled == true) return; // geri yükleme bekliyor: ilk konumlar geçerli
        try
        {
            _snapshot = ReadPositions();
        }
        catch (Exception ex)
        {
            Log.Error("Masaüstü simge konumları okunamadı", ex);
            _snapshot = null;
        }
    }

    /// <summary>
    /// Değişiklikten SONRA çağırın. Explorer yeniden dizmeyi zaman uyumsuz yaptığı için
    /// birkaç kez (0,8 sn, 2 sn ve 4 sn sonra) geri yükler.
    /// </summary>
    public static void RestoreSoon()
    {
        if (_snapshot is null) return;
        _restorePasses = 0;
        _restoreTimer ??= CreateTimer();
        _restoreTimer.Interval = TimeSpan.FromMilliseconds(800);
        _restoreTimer.Stop();
        _restoreTimer.Start();
    }

    /// <summary>Çıkışta: bekleyip hemen geri yükle (mesaj döngüsü kapanmak üzere olduğu için senkron).</summary>
    public static void RestoreBlocking()
    {
        if (_snapshot is null) return;
        _restoreTimer?.Stop();
        foreach (int wait in new[] { 600, 900 })
        {
            System.Threading.Thread.Sleep(wait);
            RestoreNow();
        }
        _snapshot = null;
    }

    private static DispatcherTimer CreateTimer()
    {
        var t = new DispatcherTimer(DispatcherPriority.Background);
        t.Tick += (_, _) =>
        {
            RestoreNow();
            _restorePasses++;
            if (_restorePasses == 1) t.Interval = TimeSpan.FromMilliseconds(1200);
            else if (_restorePasses == 2) t.Interval = TimeSpan.FromMilliseconds(2000);
            else
            {
                t.Stop();
                _snapshot = null;
            }
        };
        return t;
    }

    private static void RestoreNow()
    {
        var saved = _snapshot;
        if (saved is null) return;
        try
        {
            IntPtr lv = FindDesktopListView();
            if (lv == IntPtr.Zero) return;
            int count = Send(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
            if (count != saved.Length)
            {
                // Simge eklendi/silindi: dizinler artık aynı simgeyi göstermeyebilir, dokunma.
                Log.Info($"Masaüstü simge sayısı değişti ({saved.Length} -> {count}); konumlar geri yüklenmedi");
                _snapshot = null;
                return;
            }
            var now = ReadPositions();
            int moved = 0;
            for (int i = 0; i < count; i++)
            {
                if (now is not null && now[i].X == saved[i].X && now[i].Y == saved[i].Y) continue;
                int lParam = (saved[i].X & 0xFFFF) | (saved[i].Y << 16);
                Send(lv, LVM_SETITEMPOSITION, new IntPtr(i), new IntPtr(lParam));
                moved++;
            }
            if (moved > 0) Log.Info($"{moved} masaüstü simgesi eski yerine geri kondu");
        }
        catch (Exception ex)
        {
            Log.Error("Masaüstü simgeleri geri yüklenemedi", ex);
        }
    }

    private static Native.POINT[]? ReadPositions()
    {
        IntPtr lv = FindDesktopListView();
        if (lv == IntPtr.Zero) return null;
        int count = Send(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
        if (count <= 0 || count > 5000) return null;

        Native.GetWindowThreadProcessId(lv, out uint pid);
        IntPtr proc = ShellNative.OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
        if (proc == IntPtr.Zero) return null;
        IntPtr remote = IntPtr.Zero;
        try
        {
            var size = new UIntPtr((uint)Marshal.SizeOf<Native.POINT>());
            remote = VirtualAllocEx(proc, IntPtr.Zero, size, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
            if (remote == IntPtr.Zero) return null;
            var result = new Native.POINT[count];
            for (int i = 0; i < count; i++)
            {
                Send(lv, LVM_GETITEMPOSITION, new IntPtr(i), remote);
                if (!ReadProcessMemory(proc, remote, out result[i], size, out _)) return null;
            }
            return result;
        }
        finally
        {
            if (remote != IntPtr.Zero) VirtualFreeEx(proc, remote, UIntPtr.Zero, MEM_RELEASE);
            ShellNative.CloseHandle(proc);
        }
    }

    private static IntPtr Send(IntPtr hwnd, int msg, IntPtr w, IntPtr l)
    {
        ShellNative.SendMessageTimeout(hwnd, msg, w, l, ShellNative.SMTO_ABORTIFHUNG, 300, out IntPtr result);
        return result;
    }

    /// <summary>Masaüstü simge listesi: Progman veya (duvar kağıdı uygulamalarıyla) bir WorkerW altında.</summary>
    public static IntPtr FindDesktopListView()
    {
        IntPtr defView = ShellNative.FindWindowEx(ShellNative.FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null);
        IntPtr w = IntPtr.Zero;
        while (defView == IntPtr.Zero && (w = ShellNative.FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
            defView = ShellNative.FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null);
        return defView == IntPtr.Zero ? IntPtr.Zero : ShellNative.FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
    }

    /// <summary>Masaüstü (simgeler ve görev çubuğu) yüklendi mi? Oturum açılışında beklemek için.</summary>
    public static bool IsShellReady()
        => ShellNative.FindWindow("Shell_TrayWnd", null) != IntPtr.Zero && FindDesktopListView() != IntPtr.Zero;
}
