using System;
using System.Runtime;
using GlassShell.Interop;

namespace GlassShell.Core;

/// <summary>
/// Boşta RAM'i düşük tutmak için: yönetilen yığını sıkıştırır ve kullanılmayan sayfaları
/// Windows'a geri verir. Yalnızca seyrek anlarda çağrılır (açılıştan sonra, oyun modu
/// başlarken, ayarlar penceresi kapanınca) — sürekli çağırmak performansı düşürür.
/// </summary>
public static class MemoryTrimmer
{
    public static void Trim()
    {
        try
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            Native.SetProcessWorkingSetSize(Native.GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
        }
        catch (Exception ex)
        {
            Log.Error("Bellek boşaltılamadı", ex);
        }
    }
}

/// <summary>Görev Yöneticisi'nin "Bellek" sütunuyla aynı değer: özel çalışma kümesi.</summary>
public static class MemoryInfo
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct PROCESS_MEMORY_COUNTERS_EX2
    {
        public int cb;
        public int PageFaultCount;
        public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
            QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage,
            PrivateWorkingSetSize;
        public ulong SharedCommitUsage;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo")]
    private static extern bool GetProcessMemoryInfo(IntPtr process, ref PROCESS_MEMORY_COUNTERS_EX2 counters, int cb);

    /// <summary>Bayt cinsinden özel çalışma kümesi; desteklenmiyorsa -1.</summary>
    public static long PrivateWorkingSet()
    {
        var c = new PROCESS_MEMORY_COUNTERS_EX2 { cb = System.Runtime.InteropServices.Marshal.SizeOf<PROCESS_MEMORY_COUNTERS_EX2>() };
        return GetProcessMemoryInfo(Native.GetCurrentProcess(), ref c, c.cb) ? (long)c.PrivateWorkingSetSize.ToUInt64() : -1;
    }
}
