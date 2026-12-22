using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;
using MacMode.UI;
using Microsoft.Win32;

namespace MacMode;

/// <summary>Mac Mode oturumunun yaşam döngüsü.</summary>
internal sealed class Engine
{
    public static Engine Current { get; private set; } = null!;

    public Settings Settings { get; }
    private readonly Emergency _emergency;
    private TaskbarGuard? _guard;
    private readonly List<MenuBarWindow> _bars = [];
    private readonly List<AppBar> _reserved = [];
    private DispatcherTimer? _clock, _displayDebounce;
    private bool _bootVisible;

    public StatusService Status { get; private set; } = null!;
    public WindowTracker Tracker { get; private set; } = null!;
    private bool _stopping, _systemChanged;
    private readonly bool _gameMode = false;
    private RECT? _workArea;

    public Engine(Settings settings)
    {
        Current = this;
        Settings = settings;
        _emergency = new Emergency(() => Application.Current.Dispatcher.BeginInvoke(Stop));
    }

    /// <summary>Mac Mode'un kapladığı ekranlar.</summary>
    private List<MonitorInfo> Screens => PrimaryOnly ? [Monitors.Primary()] : Monitors.All();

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

        _bootVisible = boot;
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
            _bootVisible = false;
            ShowShell();
            windows.ForEach(w => Native.SetWindowPos(w.Hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE));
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
        yield return ("Durum servisleri", 0.6, () =>
        {
            Theme.Refresh(Settings.Appearance);
            Glass.LoadWallpaper(CurrentWallpaper());
            Status = new StatusService();
            Tracker = new WindowTracker();
            Status.Changed += () => _bars.ForEach(b => b.RefreshStatus());
            Status.VolumeChangedExternally += () => { if (Settings.VolumePop && !_gameMode) SoundController.Play("pop"); };
            Tracker.ActiveChanged += OnActiveChanged;
            Popover.KeepAbove = () => _bars.Select(b => b.Hwnd);
            Popover.CurrentChanged += () => _bars.ForEach(b => b.RefreshHighlight());
        });
        yield return ("Menü çubuğu", 0.75, () =>
        {
            BuildShell();
            StartClock();
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        });
    }

    private static string? CurrentWallpaper()
    {
        var p = WallpaperController.Current();
        if (File.Exists(p)) return p;
        var t = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
        return File.Exists(t) ? t : null;
    }

    // ---- Kabuk pencereleri ----

    private void BuildShell()
    {
        foreach (var m in Screens)
        {
            var bar = new MenuBarWindow(m, this);
            bar.ExplorerRestarted += OnExplorerRestarted;
            bar.AppBarMoved += () => _reserved.ForEach(r => r.Reposition());
            _bars.Add(bar);
            Reserve(bar.Hwnd, 1, m, m.Px(MenuBarWindow.BarHeight));
        }
        if (!_bootVisible) ShowShell();
    }

    private void ShowShell()
    {
        if (_gameMode) return;
        _bars.ForEach(b => b.Show());
    }

    private void Reserve(IntPtr hwnd, uint edge, MonitorInfo m, int size)
    {
        if (!PrimaryOnly) { _reserved.Add(new AppBar(hwnd, edge, m.Bounds, size)); return; }
        // Yalnızca ana ekran kipinde diğer görev çubukları yerinde kalır; bu yüzden AppBar yerine
        // yalnızca birincil ekranın çalışma alanı ayarlanır.
        _workArea ??= m.Bounds;
        var r = _workArea.Value;
        if (edge == 1) r.Top = m.Bounds.Top + size; else r.Bottom = m.Bounds.Bottom - size;
        _workArea = r;
        Native.SystemParametersInfo(Native.SPI_SETWORKAREA, 0, ref r, 2);
    }

    private void TearDownShell()
    {
        Popover.CloseCurrent();
        _reserved.ForEach(r => r.Dispose());
        _reserved.Clear();
        _workArea = null;
        _bars.ForEach(b => b.Close());
        _bars.Clear();
    }

    private void Rebuild()
    {
        if (_stopping) return;
        Log.Try("Yeniden kur", () => { TearDownShell(); BuildShell(); });
    }

    private void OnExplorerRestarted()
    {
        // Explorer çöktü/yeniden başladı: görev çubuğu geri gelir, AppBar kayıtları silinir.
        Log.Info("Explorer yeniden başladı");
        if (!PrimaryOnly) Taskbar.SetState(Taskbar.AutoHide);
        _guard?.Attach();
        Debounce();
    }

    private void OnDisplayChanged(object? s, EventArgs e) => Debounce();

    private void Debounce()
    {
        _displayDebounce ??= Timer(600, () => { _displayDebounce!.Stop(); _guard?.Attach(); Rebuild(); });
        _displayDebounce.Stop();
        _displayDebounce.Start();
    }

    private static DispatcherTimer Timer(int ms, Action tick)
    {
        var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => tick();
        return t;
    }

    /// <summary>Dakikada bir, tam dakika başında uyanır.</summary>
    private void StartClock()
    {
        void Arm() => _clock!.Interval = TimeSpan.FromMilliseconds(60050 - DateTime.Now.TimeOfDay.TotalMilliseconds % 60000);
        _clock = Timer(1000, () => { Arm(); _bars.ForEach(b => b.RefreshClock()); Status.Tick(); });
        Arm();
        _clock.Start();
        SystemEvents.TimeChanged += OnTimeChanged;
    }

    private void OnTimeChanged(object? s, EventArgs e) => Application.Current?.Dispatcher.BeginInvoke(() => _bars.ForEach(b => b.RefreshClock()));

    // ---- Etkin uygulama ----

    public string ActiveAppName { get; private set; } = "Finder";

    private void OnActiveChanged()
    {
        var w = Tracker.ActiveWindow;
        ActiveAppName = w == null ? "Finder" : WindowTracker.FriendlyName(w.Path);
        Popover.CloseCurrent();
        _bars.ForEach(b => b.RefreshApp());
    }

    /// <summary>Etkin uygulamanın tüm pencereleri.</summary>
    public List<AppWindow> ActiveAppWindows() =>
        Tracker.ActiveWindow is { } a ? [.. Tracker.Windows.Where(w => SameApp(w, a))] : [];

    private static bool SameApp(AppWindow a, AppWindow b) =>
        string.Equals(a.Path, b.Path, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Aumid, b.Aumid, StringComparison.OrdinalIgnoreCase);

    public void HideActiveApp() => ActiveAppWindows().ForEach(w => WindowTracker.Minimize(w.Hwnd));
    public void QuitActiveApp() => ActiveAppWindows().ForEach(w => WindowTracker.CloseWindow(w.Hwnd));

    public void HideOthers()
    {
        if (Tracker.ActiveWindow is not { } a) return;
        foreach (var w in Tracker.Windows.Where(w => !SameApp(w, a))) WindowTracker.Minimize(w.Hwnd);
    }

    public void SaveSettings() => Log.Try("Ayarları kaydet", () => Settings.Save(AppPaths.Settings));
    public void OpenSettings() { }
    public void ToggleSpotlight(MonitorInfo m) { }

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
        _clock?.Stop();
        _displayDebounce?.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.TimeChanged -= OnTimeChanged;
        TearDownShell();
        Popover.Shutdown();
        Hotkeys.Shutdown();
        _guard?.Dispose();
        Tracker?.Dispose();
        Status?.Dispose();
    }
}
