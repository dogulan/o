using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode;

internal static class Program
{
    /// <summary>Açılış bittiğinde kurulur; ikinci çift tıklama bundan sonra "Windows'a dön" demektir.</summary>
    public static readonly EventWaitHandle Ready = new(false, EventResetMode.ManualReset, @"Local\MacMode.Ready");

    [STAThread]
    private static int Main(string[] args)
    {
        Log.Path = AppPaths.LogFile;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception x) Log.Error("Beklenmeyen", x);
            Log.Try("Çökme sonrası geri yükleme", () => SystemState.Restore(Environment.ProcessId));
        };

        switch (args.FirstOrDefault())
        {
            case "--watchdog" when args.Length > 1 && uint.TryParse(args[1], out var pid): return Watchdog(pid);
            case "--restore": return RestoreAfterCrash();
            case "--exit": SignalExit(); return 0;
            case "--install": Installer.Install(); return 0;
            case "--export-icons" when args.Length > 1: _ = new Application(); UI.IconArt.Export(args[1]); return 0; // pack:// için Application gerekir
            case "--uninstall": SignalExit(); WaitForOtherInstance(); Installer.Uninstall(); return 0;
        }

        // Yeniden başlatma: eski örnek Windows'u tamamen geri yükleyip kapanana dek bekle
        if (args.Length > 1 && args[0] == "--after" && uint.TryParse(args[1], out var old) && Native.OpenProcess(0x100000, false, old) is var op && op != IntPtr.Zero)
        {
            Native.WaitForSingleObject(op, 10000);
            Native.CloseHandle(op);
        }

        using var single = new Mutex(false, @"Local\MacMode.Instance");
        if (!Acquire(single, 0))
        {
            // Simgeye yeniden çift tıklandı. Açılış sürerken gelen fazladan tıklama yok sayılır.
            if (args.Length == 0 && Ready.WaitOne(0)) SignalExit();
            return 0;
        }
        try { return Run(args); }
        finally { Ready.Reset(); single.ReleaseMutex(); }
    }

    private static int Run(string[] args)
    {
        Ready.Reset();
        var settings = Settings.Load(AppPaths.Settings);
        if (!settings.Installed && args.Length == 0)
        {
            Log.Try("İlk kurulum", Installer.Install);
            settings = Settings.Load(AppPaths.Settings);
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // 60 kare yeter; 144+ Hz ekranlarda gereksiz çizim yapılmaz.
        System.Windows.Media.Animation.Timeline.DesiredFrameRateProperty.OverrideMetadata(
            typeof(System.Windows.Media.Animation.Timeline), new FrameworkPropertyMetadata(60));
        var engine = new Engine(settings);
        app.DispatcherUnhandledException += (_, e) => { Log.Error("Arayüz", e.Exception); e.Handled = true; };
        app.SessionEnding += (_, _) => engine.Stop(); // oturum kapanırken de iz bırakma
        app.Startup += async (_, _) =>
        {
            try { await engine.StartAsync(boot: settings.BootAnimation && !args.Contains("--no-boot") && !args.Contains("--after")); }
            catch (Exception e)
            {
                Log.Error("Başlatma", e);
                engine.Stop("Mac Mode başlatılamadı ve Windows geri yüklendi.\n\nAyrıntı: " + AppPaths.LogFile);
            }
        };
        return app.Run();
    }

    private static bool Acquire(Mutex m, int ms)
    {
        try { return m.WaitOne(ms); } catch (AbandonedMutexException) { return true; }
    }

    /// <summary>
    /// Oturum açılışında (RunOnce) çalışır. Oturum açılışı sürerken başlatılan Mac Mode'un kendi kaydını da Windows hemen
    /// çalıştırabilir; açık bir Mac Mode varsa geri alınacak bir şey yoktur (silinen kaydı ana süreç yeniden yazar).
    /// </summary>
    private static int RestoreAfterCrash()
    {
        using var single = new Mutex(false, @"Local\MacMode.Instance");
        if (!Acquire(single, 0)) return 0;
        try { SystemState.Restore(); }
        finally { single.ReleaseMutex(); }
        return 0;
    }

    private static void SignalExit()
    {
        if (EventWaitHandle.TryOpenExisting(@"Local\MacMode.Exit", out var e)) using (e) e.Set();
    }

    private static void WaitForOtherInstance()
    {
        using var m = new Mutex(false, @"Local\MacMode.Instance");
        if (Acquire(m, 5000)) m.ReleaseMutex();
    }

    /// <summary>Ana süreç çökerse ya da Görev Yöneticisi'nden sonlandırılırsa Windows'u geri getirir. Beklerken CPU kullanmaz.</summary>
    private static int Watchdog(uint pid)
    {
        var p = Native.OpenProcess(0x100000, false, pid); // SYNCHRONIZE
        if (p != IntPtr.Zero)
        {
            GC.Collect();
            Native.SetProcessWorkingSetSize(Native.GetCurrentProcess(), -1, -1);
            Native.WaitForSingleObject(p, uint.MaxValue);
            Native.CloseHandle(p);
        }
        SystemState.Restore((int)pid);
        return 0;
    }
}
