using MacMode.Core;
using MacMode.Interop;
using MacMode.UI;
using Microsoft.Win32;

namespace MacMode.Sys;

/// <summary>
/// İmleçleri yalnızca bu oturum için değiştirir (SetSystemCursor). Kayıt defterindeki imleç şeması hiç
/// değişmez; bu yüzden SPI_SETCURSORS çağrısı ya da oturumu kapatıp açmak özgün imleçleri geri getirir.
/// </summary>
internal static class CursorController
{
    private const string Version = "1";

    public static void Apply(bool black)
    {
        var size = Size();
        var dir = Path.Combine(AppPaths.Cache, "cursors", $"{Version}-{(black ? "siyah" : "beyaz")}-{size}");
        Directory.CreateDirectory(dir);
        foreach (var s in CursorArt.All)
        {
            var file = Path.Combine(dir, s.Ids[0] + (s.Frames > 1 ? ".ani" : ".cur"));
            if (!File.Exists(file))
            {
                File.WriteAllBytes(file + ".tmp", CursorArt.Build(s, size, black));
                File.Move(file + ".tmp", file, true);
            }
            foreach (var id in s.Ids)
            {
                var h = Native.LoadImage(IntPtr.Zero, file, 2 /* IMAGE_CURSOR */, size, size, 0x10 /* LR_LOADFROMFILE */);
                if (h == IntPtr.Zero || !Native.SetSystemCursor(h, id)) Log.Info($"İmleç uygulanamadı: {id}"); // SetSystemCursor tanıtıcının sahibi olur
            }
        }
    }

    public static void Restore() => Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, (string?)null, 0);

    /// <summary>Kullanıcının erişilebilirlik ayarındaki imleç boyutu × ekran ölçeği.</summary>
    private static int Size()
    {
        var baseSize = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Cursors", "CursorBaseSize", 32) as int? ?? 32;
        return Math.Clamp((int)Math.Round(Math.Clamp(baseSize, 32, 256) * Monitors.Primary().Scale), 32, 255);
    }
}
