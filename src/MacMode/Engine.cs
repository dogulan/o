using System.Diagnostics;
using System.Windows;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;
using MacMode.UI;

namespace MacMode;

/// <summary>Mac Mode oturumunun yaşam döngüsü.</summary>
internal sealed class Engine
{
    public static Engine Current { get; private set; } = null!;

    public Settings Settings { get; }
    private readonly Emergency _emergency;
    private TaskbarGuard? _guard;
    private bool _stopping, _systemChanged;

    public Engine(Settings settings)
    {
        Current = this;
        Settings = settings;
        _emergency = new Emergency(() => Application.Current.Dispatcher.BeginInvoke(Stop));
    }

    private bool PrimaryOnly => Settings.Monitors == MonitorMode.Primary && Monitors.All().Count > 1;

    public async Task StartAsync(bool boot)
    {
        var clock = Stopwatch.StartNew();
        var screens = Monitors.All();
        var windows = new List<BootWindow>();
        BootWindow? main = null;
        if (boot)
        {
            foreach (var m in PrimaryOnly ? screens.Take(1) : screens)
            {
                var w = new BootWindow(m, m.Primary);
                if (m.Primary) main = w;
                w.Show();
                windows.Add(w);
            }
            await Task.WhenAll(windows.Select(w => w.FadeTo(1, 550)));
            if (_stopping) return;
            if (Settings.StartupChime) SoundController.Play("chime");
            await main!.RevealLogo();
            main.Progress(0.15);
        }

        SystemState.Begin(Settings, PrimaryOnly);
        _systemChanged = true;
        StartWatchdog();
        main?.Progress(0.3);

        foreach (var (name, weight, step) in Steps())
        {
            if (_stopping) return;
            Log.Try(name, step);
            main?.Progress(weight);
            await Task.Delay(boot ? 120 : 1);
        }

        if (boot)
        {
            // Animasyon gerçek işten kısa sürse bile göz için doğal bir süre tamamlanır.
            while (clock.ElapsedMilliseconds < 3400 && !_stopping)
            {
                main!.Progress(0.75 + 0.2 * clock.ElapsedMilliseconds / 3400);
                await Task.Delay(60);
            }
            main!.Progress(1);
            for (var i = 0; i < 40 && !main.Full && !_stopping; i++) await Task.Delay(30);
            await Task.Delay(150);
            if (_stopping) return;
            await Task.WhenAll(windows.Select(w => w.FadeTo(0, 650)));
            windows.ForEach(w => w.Close());
        }
        if (_stopping) return;
        Program.Ready.Set();
        Log.Info($"Mac Mode hazır ({clock.ElapsedMilliseconds} ms)");
    }

    private IEnumerable<(string, double, Action)> Steps()
    {
        yield return ("Görev çubuğunu gizle", 0.45, () =>
        {
            if (!PrimaryOnly) Taskbar.SetState(Taskbar.AutoHide); // ayrılan alanı serbest bırakır
            _guard = new TaskbarGuard(secondary: !PrimaryOnly);
        });
    }

    private static void StartWatchdog() => Log.Try("Bekçi", () =>
        Process.Start(new ProcessStartInfo(AppPaths.Exe, $"--watchdog {Environment.ProcessId}") { UseShellExecute = false, CreateNoWindow = true })?.Dispose());

    public void RequestExit(string reason) => _emergency.Request(reason);

    /// <summary>Windows'a döner ve süreci kapatır. Birden çok kez çağrılabilir.</summary>
    public void Stop()
    {
        if (_stopping) return;
        _stopping = true;
        var sw = Stopwatch.StartNew();
        Log.Try("Modülleri kapat", CloseModules);
        if (_systemChanged) Log.Try("Geri yükle", () => SystemState.Restore());
        _emergency.MarkExited();
        Log.Info($"Kapandı ({sw.ElapsedMilliseconds} ms)");
        Application.Current.Shutdown();
    }

    private void CloseModules()
    {
        SoundController.Stop();
        _guard?.Dispose();
    }
}
