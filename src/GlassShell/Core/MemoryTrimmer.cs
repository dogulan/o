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
