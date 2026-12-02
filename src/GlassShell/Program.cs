using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using GlassShell.Core;
using GlassShell.Interop;

namespace GlassShell;

public static class Program
{
    private const string MutexName = @"Local\GlassShell.SingleInstance";
    public const string ShowSettingsEventName = @"Local\GlassShell.ShowSettings";
    public const string QuitEventName = @"Local\GlassShell.Quit";

    public static string Version { get; } = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>Çalışan kopyanın kimliği: %AppData%\GlassShell\instance.txt (pid, sürüm, exe yolu).</summary>
    public static string InstanceFile => Path.Combine(SettingsService.Folder, "instance.txt");

    [STAThread]
    public static int Main(string[] args)
    {
        // Kurtarma: "GlassShell.exe --restore-taskbar" Windows görev çubuğunu her durumda geri getirir.
        if (Array.Exists(args, a => a.Equals("--restore-taskbar", StringComparison.OrdinalIgnoreCase)))
        {
            TaskbarController.Restore();
            ShellNative.ShowWindow(ShellNative.FindWindow("Shell_TrayWnd", null), ShellNative.SW_SHOWNA);
            return 0;
        }

        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            // Aynı sürüm ve aynı exe zaten çalışıyor: ona "ayarları aç" de ve çık
            // (masaüstü kısayoluna tıklamak ayarları açar).
            if (IsSameInstanceRunning())
            {
                Signal(ShowSettingsEventName);
                return 0;
            }

            // Farklı sürüm veya farklı konumdaki exe: eskisini kapat, yerine geç.
            // (v0.2.1'e kadar yeni exe'yi açmak sadece eski kopyanın ayarlarını gösteriyordu; yeni
            // sürüm hiç çalışmıyordu. Bu blok o hatayı kökten çözer.)
            if (!TakeOver(mutex)) return 1;
        }

        Log.Info($"GlassShell {Version} başlıyor: {Environment.ProcessPath}");
        using var showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName);
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
        WriteInstanceFile();
        try
        {
            var app = new App(args, showSettings, quit);
            return app.Run();
        }
        finally
        {
            try { File.Delete(InstanceFile); } catch { }
        }
    }

    private static bool IsSameInstanceRunning()
    {
        try
        {
            var lines = File.ReadAllLines(InstanceFile);
            if (lines.Length < 3 || !int.TryParse(lines[0], out int pid)) return false;
            using var p = Process.GetProcessById(pid); // ölmüşse hata fırlatır
            return lines[1] == Version && string.Equals(lines[2], Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool TakeOver(Mutex mutex)
    {
        Log.Info($"Başka bir GlassShell kopyası çalışıyor; {Version} sürümü devralıyor");

        // 1) Yeni nesil kopyalar düzgün kapanır (görev çubuğunu geri verir).
        if (Signal(QuitEventName) && WaitMutex(mutex, 10_000)) return true;

        // 2) Eski sürümler (0.1 / 0.2) "kapan" sinyalini tanımaz: zorla kapat.
        int self = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName("GlassShell"))
        {
            using (p)
            {
                if (p.Id == self) continue;
                try
                {
                    RemoveLegacyAppBars((uint)p.Id); // v0.2'nin ekranda ayırdığı alanı bırak
                    p.Kill();
                    p.WaitForExit(5000);
                    Log.Info($"Eski kopya kapatıldı (pid {p.Id})");
                }
                catch (Exception ex)
                {
                    Log.Error($"Eski kopya kapatılamadı (pid {p.Id})", ex);
                }
            }
        }
        if (WaitMutex(mutex, 5_000)) return true;

        Log.Error("Önceki kopya kapanmadı; bu kopya çıkıyor");
        return false;
    }

    private static bool WaitMutex(Mutex mutex, int ms)
    {
        try { return mutex.WaitOne(ms); }
        catch (AbandonedMutexException) { return true; } // önceki kopya zorla kapandı: mutex artık bizim
    }

    private static bool Signal(string name)
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(name);
            ev.Set();
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>v0.2.x Dock'u ekranda yer ayırıyordu (AppBar); süreç öldürülmeden önce kaydı sil.</summary>
    private static void RemoveLegacyAppBars(uint pid)
    {
        ShellNative.EnumWindows((h, _) =>
        {
            Native.GetWindowThreadProcessId(h, out uint wpid);
            if (wpid == pid && ShellNative.GetWindowTitle(h) == "GlassShell Dock")
            {
                var d = ShellNative.NewAppBarData(h);
                ShellNative.SHAppBarMessage(ShellNative.ABM_REMOVE, ref d);
            }
            return true;
        }, IntPtr.Zero);
    }

    private static void WriteInstanceFile()
    {
        try
        {
            Directory.CreateDirectory(SettingsService.Folder);
            File.WriteAllLines(InstanceFile, new[] { Environment.ProcessId.ToString(), Version, Environment.ProcessPath ?? "" });
        }
        catch (Exception ex)
        {
            Log.Error("instance.txt yazılamadı", ex);
        }
    }
}
