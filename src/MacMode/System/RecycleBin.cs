using System.Runtime.InteropServices;
using System.Windows.Interop;
using MacMode.Core;
using MacMode.Interop;

namespace MacMode.Sys;

/// <summary>Çöp Sepeti durumu; kabuk bildirimiyle güncellenir.</summary>
internal sealed class RecycleBin : IDisposable
{
    private const uint Message = Native.WM_APP + 2;
    private readonly HwndSource _source;
    private readonly uint _registration;

    public bool Full { get; private set; }
    public long Count { get; private set; }
    public event Action? Changed;

    public RecycleBin()
    {
        _source = new HwndSource(new HwndSourceParameters("MacModeTrash") { ParentWindow = -3, WindowStyle = 0 });
        _source.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if ((uint)msg == Message) { handled = true; Refresh(); }
            return IntPtr.Zero;
        });
        if (Native.SHGetSpecialFolderLocation(IntPtr.Zero, 10, out var pidl) == 0) // CSIDL_BITBUCKET
        {
            var e = new Native.SHChangeNotifyEntry { pidl = pidl, fRecursive = true };
            // Kabuk + kesme düzeyi; oluşturma, silme, klasör, güncelleme olayları
            _registration = Native.SHChangeNotifyRegister(_source.Handle, 3, 0x1 | 0x2 | 0x4 | 0x8 | 0x10 | 0x1000 | 0x2000 | 0x20000, Message, 1, ref e);
            Marshal.FreeCoTaskMem(pidl);
        }
        Refresh();
    }

    public void Refresh()
    {
        var i = new Native.SHQUERYRBINFO { cbSize = Marshal.SizeOf<Native.SHQUERYRBINFO>() };
        if (Native.SHQueryRecycleBin(null, ref i) != 0) return;
        Count = i.i64NumItems;
        var full = Count > 0;
        if (full == Full) return;
        Full = full;
        Changed?.Invoke();
    }

    public static void Open() => Power.Open("explorer.exe", "shell:RecycleBinFolder");

    /// <summary>Onay penceresini çağıran gösterir.</summary>
    public void Empty() => Task.Run(() =>
    {
        // Onay, ilerleme ve ses kapalı: ses şemasından bağımsız kendi sesimizi çalarız
        if (Native.SHEmptyRecycleBin(IntPtr.Zero, null, 1 | 2 | 4) == 0) SoundController.Play("trash");
        _source.Dispatcher.BeginInvoke(Refresh);
    });

    /// <summary>Dosyaları (geri alınabilir şekilde) çöpe taşır.</summary>
    public void Move(IEnumerable<string> files)
    {
        var from = string.Join('\0', files) + "\0\0";
        Task.Run(() => Log.Try("Çöpe taşı", () =>
        {
            var op = new Native.SHFILEOPSTRUCT { wFunc = 3, pFrom = from, fFlags = 0x40 | 0x10 | 0x4000 }; // FO_DELETE; ALLOWUNDO | NOCONFIRMATION | WANTNUKEWARNING (çöpe sığmayan dosya sessizce silinmesin)
            _ = Native.SHFileOperation(ref op);
            _source.Dispatcher.BeginInvoke(Refresh);
        }));
    }

    public void Dispose()
    {
        if (_registration != 0) Native.SHChangeNotifyDeregister(_registration);
        _source.Dispose();
    }
}
