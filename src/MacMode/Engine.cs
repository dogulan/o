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
    private readonly List<DockWindow> _docks = [];
    private readonly List<AppBar> _reserved = [];
    private DockModel? _dock;
    private LaunchpadWindow? _launchpad;
    private int _day = DateTime.Today.Day;
    private DispatcherTimer? _clock, _displayDebounce, _layout, _trim;
    private bool _bootVisible;

    public StatusService Status { get; private set; } = null!;
    public WindowTracker Tracker { get; private set; } = null!;
    public AppIndex Apps { get; } = new();
    public RecycleBin Trash { get; private set; } = null!;
    private bool _stopping, _systemChanged;
    /// <summary>Tam ekran uygulama/oyun olan ekran; null = yok.</summary>
    private string? _fullscreen;
    private IntPtr _fullscreenWindow;
    private TrafficLightWindow? _lights;
    private SpotlightWindow? _spotlight;
    private SettingsWindow? _settingsWindow;
    private string? _spotlightHotkey;
    private RECT? _workArea;
    private DateTime _workAreaSet;

    public Engine(Settings settings)
    {
        Current = this;
        Settings = settings;
        _emergency = new Emergency(() => Application.Current.Dispatcher.BeginInvoke(Stop));
    }

    /// <summary>Mac Mode'un kapladığı ekranlar.</summary>
    private List<MonitorInfo> Screens => PrimaryOnly ? [Monitors.Primary()] : Monitors.All();

    private bool PrimaryOnly => Settings.Monitors == MonitorMode.Primary;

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
        MeasureWindows();
        TrimSoon();
        Program.Ready.Set();
        Log.Info($"Mac Mode hazır ({clock.ElapsedMilliseconds} ms)");
    }

    /// <summary>Explorer'ın kaydırdığı pencereleri, kayma bitince ölçer (çıkışta geri alınabilsinler diye).</summary>
    private void MeasureWindows()
    {
        _layout = Timer(1500, () =>
        {
            _layout!.Stop();
            Log.Try("Pencere ölçümü", () => SystemState.Update(WindowLayout.Measure));
        });
        _layout.Start();
    }

    private IEnumerable<(string, double, Action)> Steps()
    {
        yield return ("Görev çubuğunu gizle", 0.45, () =>
        {
            if (!PrimaryOnly) Taskbar.SetState(Taskbar.AutoHide); // ayrılan alanı serbest bırakır
            _guard = new TaskbarGuard(secondary: !PrimaryOnly);
        });
        yield return ("Duvar kağıdı, imleç ve sesler", 0.55, ApplyLook);
        yield return ("Durum servisleri", 0.65, () =>
        {
            Theme.Refresh(Settings.Appearance);
            Glass.LoadWallpaper(Settings.ChangeWallpaper ? WallpaperFile() : CurrentWallpaper());
            Status = new StatusService();
            Tracker = new WindowTracker();
            Trash = new RecycleBin();
            Trash.Changed += () => _docks.ForEach(d => d.RefreshDynamicIcons());
            _dock = new DockModel(Settings, Apps, Tracker);
            _dock.Update();
            _dock.Changed += () => _docks.ForEach(d => d.Rebuild());
            Apps.Loaded += () => Application.Current?.Dispatcher.BeginInvoke(() => { if (!_stopping) _dock.EnsureDefaults(SaveSettings); });
            _ = Apps.LoadAsync();
            Status.Changed += () => _bars.ForEach(b => b.RefreshStatus());
            Status.VolumeChangedExternally += () => { if (Settings.VolumePop && _fullscreen == null) SoundController.Play("pop"); };
            Tracker.ActiveChanged += OnActiveChanged;
            Tracker.ActiveMoved += _ => OnActiveMoved();
            Tracker.WindowsChanged += OnActiveMoved;
            Popover.KeepAbove = () => _bars.Select(b => b.Hwnd);
            Popover.CurrentChanged += () => _bars.ForEach(b => b.RefreshHighlight());
        });
        yield return ("Menü çubuğu ve Dock", 0.75, () =>
        {
            var reserved = Screens.Max(m => Math.Max(m.Px(MenuBarWindow.BarHeight), m.Px(DockWindow.ReservedHeight(Settings))));
            SystemState.Update(x => x.ReservedPixels = reserved);
            BuildShell();
            StartClock();
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            RegisterSpotlight();
            OnActiveMoved();
        });
    }

    // ---- Duvar kağıdı, imleç, ses ----

    private string? WallpaperFile() => WallpaperPath(Settings.Wallpaper);

    /// <summary>Gömülü ad → çıkarılmış dosya; tam yol → kendisi.</summary>
    public static string? WallpaperPath(string name) =>
        Path.IsPathRooted(name) ? File.Exists(name) ? name : AppPaths.Extract("wallpapers/Alacakaranlik.jpg") : AppPaths.Extract($"wallpapers/{name}.jpg");

    private void ApplyLook()
    {
        if (Settings.ChangeWallpaper) Log.Try("Duvar kağıdı", () => { if (WallpaperFile() is { } w) WallpaperController.Apply(w, PrimaryOnly); });
        if (Settings.ChangeCursors) Log.Try("İmleçler", () => CursorController.Apply(Settings.BlackCursor));
        if (Settings.SystemSounds) Log.Try("Ses şeması", SoundController.Apply);
    }

    /// <summary>Ayarlar penceresinden: değişikliği hemen uygular. Kapatılan özellik özgün Windows hâline döner.</summary>
    public void ApplySettings(bool look = false, bool shell = false)
    {
        SaveSettings();
        if (look)
        {
            // Açılışta kapalı olan bir özellik şimdi açıldıysa önce yedeği alınır.
            SystemState.Update(s =>
            {
                if (Settings.ChangeWallpaper && s.Wallpaper == null) WallpaperController.Capture(s);
                if (Settings.SystemSounds && !SoundController.IsCaptured(s)) SoundController.Capture(s);
                s.Cursors |= Settings.ChangeCursors;
            });
            SystemState.Revert(wallpaper: !Settings.ChangeWallpaper, cursors: !Settings.ChangeCursors, sounds: !Settings.SystemSounds);
            ApplyLook();
            Glass.LoadWallpaper(Settings.ChangeWallpaper ? WallpaperFile() : CurrentWallpaper());
        }
        if (look || shell) { Theme.Refresh(Settings.Appearance); Rebuild(); }
        OnActiveMoved();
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
            bar.WorkAreaChanged += KeepWorkArea;
            bar.AppBarMoved += () => _reserved.ForEach(r => r.Reposition());
            _bars.Add(bar);
            Reserve(bar.Hwnd, 1, m, m.Px(MenuBarWindow.BarHeight));
            var dock = new DockWindow(m, this, _dock!);
            _docks.Add(dock);
            if (!Settings.DockAutoHide) Reserve(dock.Hwnd, 3, m, m.Px(DockWindow.ReservedHeight(Settings)));
        }
        if (!_bootVisible) ShowShell();
    }

    private void ShowShell()
    {
        foreach (var b in _bars) if (b.Device != _fullscreen) b.Show();
        foreach (var d in _docks) if (d.Device != _fullscreen) d.Show();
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

    /// <summary>Yalnızca ana ekran kipi: Explorer çalışma alanını kendi görev çubuğuna göre geri aldıysa yeniden ayarlar.</summary>
    private void KeepWorkArea()
    {
        if (_workArea is not { } r || _stopping || Monitors.Primary().Work.SameAs(r) || (DateTime.UtcNow - _workAreaSet).TotalSeconds < 2) return;
        _workAreaSet = DateTime.UtcNow; // Explorer ile çekişmeye girme
        Native.SystemParametersInfo(Native.SPI_SETWORKAREA, 0, ref r, 2);
    }

    private void TearDownShell()
    {
        Popover.CloseCurrent();
        _reserved.ForEach(r => r.Dispose());
        _reserved.Clear();
        _workArea = null;
        _launchpad?.Close();
        _spotlight?.Close();
        _lights?.Close();
        _lights = null;
        _docks.ForEach(d => d.Close());
        _docks.Clear();
        _bars.ForEach(b => b.Close());
        _bars.Clear();
    }

    private void Rebuild()
    {
        if (_stopping) return;
        Log.Try("Yeniden kur", () => { TearDownShell(); BuildShell(); OnActiveMoved(); });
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
        _clock = Timer(1000, () => { ArmClock(); Minute(); });
        ArmClock();
        SystemEvents.TimeChanged += OnTimeChanged;
    }

    private void ArmClock()
    {
        _clock!.Interval = TimeSpan.FromMilliseconds(60050 - DateTime.Now.TimeOfDay.TotalMilliseconds % 60000);
        _clock.Start();
    }

    private void Minute()
    {
        _bars.ForEach(b => b.RefreshClock());
        Status.Tick();
        if (_day == DateTime.Today.Day) return;
        _day = DateTime.Today.Day;
        _docks.ForEach(d => d.RefreshDynamicIcons());
    }

    private void OnTimeChanged(object? s, EventArgs e) => Application.Current?.Dispatcher.BeginInvoke(() => _bars.ForEach(b => b.RefreshClock()));

    // ---- Etkin uygulama ----

    public string ActiveAppName { get; private set; } = "Finder";

    private void OnActiveChanged()
    {
        var w = Tracker.ActiveWindow;
        ActiveAppName = w == null ? "Finder" : AppName(w);
        Popover.CloseCurrent();
        _bars.ForEach(b => b.RefreshApp());
        OnActiveMoved();
    }

    // ---- Tam ekran / oyun kipi ve trafik ışıkları ----

    /// <summary>Etkin pencere değişti, taşındı ya da boyutlandı.</summary>
    private void OnActiveMoved()
    {
        if (_stopping || _bars.Count == 0) return;
        SetFullscreen(Settings.GameMode ? FullscreenDevice() : null);
        if (!Settings.TrafficLights || _bootVisible) { _lights?.Close(); _lights = null; return; }
        _lights ??= new TrafficLightWindow();
        _lights.Follow(_fullscreen == null ? Tracker.Active : IntPtr.Zero, ScreenOf);
    }

    /// <summary>Pencerenin ekranı; Mac Mode o ekranı kaplamıyorsa null.</summary>
    private MonitorInfo? ScreenOf(IntPtr h) =>
        Monitors.Get(Native.MonitorFromWindow(h, 2)) is { } m && (!PrimaryOnly || m.Primary) ? m : null;

    private string? FullscreenDevice()
    {
        if (Covered(Tracker.Active) is { } d) { _fullscreenWindow = Tracker.Active; return d; }
        // İkinci ekranda çalışırken birinci ekrandaki oyun/video tam ekran kalabilir
        if (Covered(_fullscreenWindow) is { } old && (Tracker.Active == IntPtr.Zero || ScreenOf(Tracker.Active)?.Device != old)) return old;
        _fullscreenWindow = IntPtr.Zero;
        return null;
    }

    /// <summary>Pencere bir ekranın tamamını kaplıyorsa o ekran.</summary>
    private string? Covered(IntPtr h)
    {
        if (h == IntPtr.Zero || !Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.IsCloaked(h) || ScreenOf(h) is not { } m) return null;
        var caption = ((long)Native.GetWindowLongPtr(h, Native.GWL_STYLE) & Native.WS_CAPTION) == Native.WS_CAPTION;
        var (r, b) = (Native.VisibleBounds(h), m.Bounds);
        return Fullscreen.Covers((r.Left, r.Top, r.Right, r.Bottom), (b.Left, b.Top, b.Right, b.Bottom), caption && Native.IsZoomed(h)) ? m.Device : null;
    }

    /// <summary>
    /// Oyun kipi: o ekrandaki çubuk ve Dock gizlenir, saat ve durum sorguları durur, bellek işletim sistemine bırakılır.
    /// Bu sırada çalışan tek şey, pencere değişimini bekleyen (CPU harcamayan) olay dinleyicisidir.
    /// </summary>
    private void SetFullscreen(string? device)
    {
        if (device == _fullscreen) return;
        _fullscreen = device;
        Log.Info(device == null ? "Tam ekran bitti" : "Tam ekran uygulama: katman gizlendi");
        Popover.CloseCurrent();
        _launchpad?.Dismiss();
        foreach (var b in _bars) if (b.Device == device) b.Hide();
        foreach (var d in _docks) if (d.Device == device) d.Hide();
        if (device != null)
        {
            if (_bars.All(b => b.Device == device)) _clock?.Stop();
            UnregisterSpotlight(); // Alt+Space oyuna kalsın
            Native.SetProcessWorkingSetSize(Native.GetCurrentProcess(), -1, -1);
            return;
        }
        if (!_bootVisible) ShowShell();
        RegisterSpotlight();
        ArmClock();
        Minute();
    }

    /// <summary>Store uygulamalarında exe adı anlamsızdır; dizindeki adı kullanılır.</summary>
    private string AppName(AppWindow w) =>
        w.Aumid?.Contains('!') == true && Apps.ForWindow(w.Aumid, "") is { } e && IconService.ArtFor(w.Path) == null ? e.Name : WindowTracker.FriendlyName(w.Path);

    public void ToggleLaunchpad(MonitorInfo m)
    {
        if (_launchpad != null) { _launchpad.Dismiss(); return; }
        Popover.CloseCurrent();
        _launchpad = new LaunchpadWindow(m, this) { Cancelled = ReturnFocus() };
        _launchpad.Closed += (_, _) => { _launchpad = null; TrimSoon(); };
        _launchpad.Open();
    }

    public void ConfirmEmptyTrash(MonitorInfo m) =>
        AlertWindow.Ask(m, "Çöp Sepeti'ndeki öğeleri kalıcı olarak silmek istediğinizden emin misiniz?", "Bu işlemi geri alamazsınız.", "Çöp Sepetini Boşalt", Trash.Empty);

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

    public void OpenSettings()
    {
        if (_settingsWindow != null) { _settingsWindow.Present(); return; }
        _settingsWindow = new SettingsWindow(Screens.FirstOrDefault(m => m.Handle == Monitors.FromCursor().Handle) ?? Monitors.Primary(), this);
        _settingsWindow.Closed += (_, _) => { _settingsWindow = null; TrimSoon(); };
        _settingsWindow.Present();
    }

    public void ToggleSpotlight(MonitorInfo m)
    {
        if (_spotlight != null) { _spotlight.Dismiss(); return; }
        Popover.CloseCurrent();
        _launchpad?.Dismiss();
        _spotlight = new SpotlightWindow(m, this) { Cancelled = ReturnFocus() };
        _spotlight.Closed += (_, _) => { _spotlight = null; TrimSoon(); };
        _spotlight.Open();
    }

    public void ResetDock()
    {
        Settings.DockPinned = null;
        _dock!.EnsureDefaults(SaveSettings);
    }

    /// <summary>Kullanılabilen Spotlight kısayolu; ikisi de başka uygulamadaysa null.</summary>
    public string? SpotlightHotkey => _spotlightHotkey;

    private void RegisterSpotlight()
    {
        if (_spotlightHotkey != null) return;
        void Open() => ToggleSpotlight(Screens.FirstOrDefault(m => m.Handle == Monitors.FromCursor().Handle) ?? Monitors.Primary());
        if (Hotkeys.Register(Native.MOD_ALT | Native.MOD_NOREPEAT, 0x20, Open)) _spotlightHotkey = "Alt+Space";
        else if (Hotkeys.Register(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, 0x20, Open)) _spotlightHotkey = "Ctrl+Alt+Space";
        if (_spotlightHotkey != "Alt+Space") Log.Info("Alt+Space başka bir uygulamada; Spotlight kısayolu: " + (_spotlightHotkey ?? "yok"));
    }

    private void UnregisterSpotlight() { Hotkeys.Unregister(0x20); _spotlightHotkey = null; }

    /// <summary>Mac Mode'u kapatıp yeniden açar (ekran düzeni gibi baştan kurulması gereken ayarlar için).</summary>
    public void Relaunch()
    {
        SaveSettings();
        Process.Start(new ProcessStartInfo(AppPaths.Exe, $"--after {Environment.ProcessId}") { UseShellExecute = false })?.Dispose();
        RequestExit("yeniden başlatma");
    }

    private static void StartWatchdog() => Log.Try("Bekçi", () =>
        Process.Start(new ProcessStartInfo(AppPaths.Exe, $"--watchdog {Environment.ProcessId}") { UseShellExecute = false, CreateNoWindow = true })?.Dispose());

    public void RequestExit(string reason) => _emergency.Request(reason);

    /// <summary>Windows'a döner ve süreci kapatır. Birden çok kez çağrılabilir.</summary>
    public void Stop() => Stop(null);

    /// <param name="message">Windows geri geldikten sonra kullanıcıya gösterilecek hata.</param>
    public void Stop(string? message)
    {
        if (_stopping) return;
        _stopping = true;
        var sw = Stopwatch.StartNew();
        Program.Ready.Reset();
        _guard?.Dispose(); // görev çubuğunu yeniden gizlemesin
        // Kullanıcı Windows'u hemen görsün: geri yükleme, arayüz kapanırken yan iş parçacığında ilerler.
        var restore = new Thread(() => { if (_systemChanged) Log.Try("Geri yükle", () => SystemState.Restore()); }) { Name = "Geri yükleme" };
        restore.SetApartmentState(ApartmentState.STA);
        restore.Start();
        Log.Try("Modülleri kapat", CloseModules);
        var ui = sw.ElapsedMilliseconds;
        restore.Join();
        Log.Info($"Kapandı ({sw.ElapsedMilliseconds} ms, arayüz {ui} ms)");
        _emergency.MarkExited();
        if (message != null) MessageBox.Show(message, "Mac Mode", MessageBoxButton.OK, MessageBoxImage.Warning);
        // Her şey geri yüklendi ve kaydedildi: çalışma zamanının kapanış beklemelerini atla, bellek anında boşalsın.
        Native.TerminateProcess(Native.GetCurrentProcess(), 0);
    }

    /// <summary>Büyük pencereler (Launchpad, Spotlight, Ayarlar) kapandıktan sonra belleği geri verir.</summary>
    public void TrimSoon()
    {
        _trim ??= Timer(3000, () =>
        {
            _trim!.Stop();
            GC.Collect();
            GC.WaitForPendingFinalizers(); // bit eşlem tanıtıcıları
            GC.Collect();
            Native.SetProcessWorkingSetSize(Native.GetCurrentProcess(), -1, -1);
        });
        _trim.Stop();
        _trim.Start();
    }

    /// <summary>Launchpad ya da Spotlight seçim yapılmadan kapanınca odak önceki uygulamaya döner.</summary>
    private Action ReturnFocus()
    {
        var previous = Native.GetForegroundWindow();
        return () => { if (!_stopping && previous != IntPtr.Zero && Native.IsWindow(previous) && !Native.IsIconic(previous)) Native.SetForegroundWindow(previous); };
    }

    private void CloseModules()
    {
        SoundController.Stop();
        _clock?.Stop();
        _displayDebounce?.Stop();
        _layout?.Stop();
        _trim?.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.TimeChanged -= OnTimeChanged;
        _settingsWindow?.Close();
        TearDownShell();
        Popover.Shutdown();
        Hotkeys.Shutdown();
        _guard?.Dispose();
        _dock?.Dispose();
        Trash?.Dispose();
        Tracker?.Dispose();
        Status?.Dispose();
    }
}
