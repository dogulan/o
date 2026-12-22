using System.Diagnostics;
using MacMode.Core;
using MacMode.Interop;

namespace MacMode.Sys;

/// <summary>Oturum ve güç komutları. Yeniden başlatma/kapatma öncesi Windows geri yüklenir.</summary>
internal static class Power
{
    public static void Sleep() => Task.Run(() => Native.SetSuspendState(false, false, false));
    public static void Lock() => Native.LockWorkStation();
    public static void Restart() => Leave("/r /t 0");
    public static void ShutDown() => Leave("/s /hybrid /t 0");
    public static void SignOut() => Leave("/l");

    private static void Leave(string args)
    {
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), args) { CreateNoWindow = true, UseShellExecute = false })?.Dispose();
        Engine.Current.RequestExit("güç: " + args);
    }

    /// <summary>Uygulama, dosya, klasör ya da ms-settings: bağlantısı açar.</summary>
    public static bool Open(string target, string args = "") => Log.Try("Aç: " + target, () =>
        Process.Start(new ProcessStartInfo(target, args) { UseShellExecute = true })?.Dispose());
}
