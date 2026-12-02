using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using GlassShell.Core;
using GlassShell.Modules.FloatingDock;
using GlassShell.Modules.Notch;
using GlassShell.Services;
using GlassShell.UI;

namespace GlassShell;

/// <summary>
/// Uygulama kabuğu: servisleri kurar, modülleri yönetir (aç/kapat, uyku/uyanma),
/// tepsi simgesini ve kısayolları bağlar.
/// </summary>
public sealed class App : Application
{
    public static App Instance { get; private set; } = null!;
    public static SettingsService Settings { get; private set; } = null!;

    private readonly string[] _args;
    private readonly EventWaitHandle _showSettingsEvent;
    private readonly EventWaitHandle _quitEvent;
    private RegisteredWaitHandle? _showSettingsWait;
    private RegisteredWaitHandle? _quitWait;

    public PerformanceGuard Guard { get; } = new();
    public MediaService Media { get; private set; } = null!;
    public AudioService Audio { get; } = new();
    public ClipboardHistory ClipboardHistory { get; } = new();
    public TrayHost Tray { get; private set; } = null!;
    public SystemStatus Status { get; private set; } = null!;

    private readonly List<IModule> _modules = new();
    private NotchModule _notch = null!;
    private DockModule _dock = null!;
    private SettingsWindow? _settingsWindow;
    private string _hotkeySignature = "";
    private string _themeSignature = "";
    private bool _layeredMode;
    private bool _exiting;

    public App(string[] args, EventWaitHandle showSettingsEvent, EventWaitHandle quitEvent)
    {
        Instance = this;
        _args = args;
        _showSettingsEvent = showSettingsEvent;
        _quitEvent = quitEvent;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        DispatcherUnhandledException += (_, e) =>
        {
            Log.Error("Beklenmeyen hata (UI)", e.Exception);
            e.Handled = true; // tek bir hata yüzünden tüm kabuğu düşürme
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Beklenmeyen hata", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("Gözlenmeyen görev hatası", e.Exception); e.SetObserved(); };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Log.Info($"Sistem: {Environment.OSVersion}, .NET {Environment.Version}");

        Settings = new SettingsService();
        Settings.Load();

        Ui.LoadStyles(this);
        ThemeManager.Apply(Settings.Current.Theme);
        _layeredMode = GlassWindow.IsLayeredMode(Settings.Current.Theme);

        // Otomatik başlatma kaydı her açılışta BU exe'yi göstersin (yeni sürüm farklı klasörde olabilir)
        if (Settings.Current.General.AutoStart || Autostart.IsEnabled())
            Autostart.Set(Settings.Current.General.AutoStart);

        // Önceki bir oturum (veya eski sürüm) görev çubuğunu değiştirip düzgün kapanmadıysa önce
        // temiz duruma dön; Dock başlarken istenen modu yeniden uygular.
        TaskbarController.Restore();

        // ---------------- servisler
        Status = new SystemStatus(Dispatcher);
        Media = new MediaService(Dispatcher);
        _ = Media.InitializeAsync();

        Tray = new TrayHost();
        Tray.ShowIcon(TrayTooltip);
        Tray.LeftClick += ShowSettings;
        Tray.ClipboardChanged += ClipboardHistory.OnClipboardUpdate;
        Tray.DisplayChanged += OnDisplayChanged;
        Tray.MenuFactory = BuildTrayMenu;
        Tray.PowerChanged += Status.OnPowerChanged;

        // ---------------- modüller (Faz 3'te Widget'lar buraya eklenecek)
        _notch = new NotchModule(Media, Audio, ClipboardHistory);
        _dock = new DockModule(Media, Audio, Status);
        Tray.ShellHook += _dock.OnShellHook;
        Tray.TaskbarCreated += _dock.OnExplorerRestarted;
        _modules.Add(_notch);
        _modules.Add(_dock);
        Guard.SuspendChanged += OnSuspendChanged;
        Guard.Polled += TaskbarController.Enforce;

        // Windows ile açıldıysa masaüstü (simgeler, görev çubuğu) tamamen yüklenmeden hiçbir şeye
        // dokunma: aksi halde Explorer simgeleri yerleştirirken çalışma alanı değişir ve simgeler dağılır.
        if (_args.Contains("--autostart")) StartWhenShellReady();
        else StartModules();

        RegisterHotkeys();
        Settings.Changed += OnSettingsChanged;

        _showSettingsWait = ThreadPool.RegisterWaitForSingleObject(_showSettingsEvent,
            (_, _) => Dispatcher.InvokeAsync(ShowSettings), null, Timeout.Infinite, executeOnlyOnce: false);
        // Yeni bir sürüm açıldığında bu kopyadan düzgünce kapanmasını ister
        _quitWait = ThreadPool.RegisterWaitForSingleObject(_quitEvent,
            (_, _) => Dispatcher.InvokeAsync(() => { Log.Info("Yeni kopya devralıyor; kapanılıyor"); ExitApp(); }),
            null, Timeout.Infinite, executeOnlyOnce: true);

        // Elle açıldıysa (masaüstü kısayolu, exe'ye çift tık) ayarları göster;
        // Windows ile otomatik başladıysa sessizce arka planda çalış.
        if (!_args.Contains("--autostart") || Settings.IsFirstRun)
            ShowSettings();

        // Açılış sonrası geçici bellek kullanımını bırak
        var trim = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        trim.Tick += (_, _) => { trim.Stop(); MemoryTrimmer.Trim(); };
        trim.Start();
    }

    // ==================================================================== modüller
    private bool _modulesStarted;

    private void StartModules()
    {
        if (_modulesStarted || _exiting) return;
        _modulesStarted = true;
        ApplyModules();
        Guard.Start(Settings.Current.General);
    }

    private void StartWhenShellReady()
    {
        var started = DateTime.UtcNow;
        DateTime? readyAt = null;
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        t.Tick += (_, _) =>
        {
            if (readyAt is null && TaskbarController.IsShellReady()) readyAt = DateTime.UtcNow;
            bool settled = readyAt is not null && DateTime.UtcNow - readyAt.Value > TimeSpan.FromSeconds(4);
            if (settled || DateTime.UtcNow - started > TimeSpan.FromSeconds(90))
            {
                t.Stop();
                Log.Info($"Masaüstü hazır, modüller başlatılıyor ({(DateTime.UtcNow - started).TotalSeconds:0} sn beklendi)");
                StartModules();
            }
        };
        t.Start();
    }

    private void ApplyModules()
    {
        var s = Settings.Current;
        foreach (var m in _modules)
        {
            bool want = m.IsEnabled(s);
            try
            {
                if (want && !m.IsRunning)
                {
                    m.Start();
                    if (Guard.IsSuspended) m.Suspend();
                    Log.Info($"Modül başlatıldı: {m.DisplayName}");
                }
                else if (!want && m.IsRunning)
                {
                    m.Stop();
                    Log.Info($"Modül durduruldu: {m.DisplayName}");
                }
                else if (m.IsRunning)
                {
                    m.ApplySettings(s);
                }
            }
            catch (Exception ex)
            {
                Log.Error($"Modül hatası: {m.DisplayName}", ex);
            }
        }
    }

    private void OnSettingsChanged(AppSettings s)
    {
        var t = s.Theme;
        string themeSig = $"{t.Backdrop}|{t.Tint}|{t.TintOpacity}|{t.Accent}|{t.Foreground}";
        if (themeSig != _themeSignature)
        {
            _themeSignature = themeSig;
            ThemeManager.Apply(t);
            bool layered = GlassWindow.IsLayeredMode(t);
            if (layered != _layeredMode)
            {
                // Ultra Performans <-> bulanık: pencere türü değişir, modül pencerelerini yeniden kur
                _layeredMode = layered;
                foreach (var m in _modules.Where(m => m.IsRunning))
                {
                    try { m.Recreate(); }
                    catch (Exception ex) { Log.Error($"Pencere yeniden oluşturulamadı: {m.DisplayName}", ex); }
                }
            }
        }
        Guard.Configure(s.General);
        if (Autostart.IsEnabled() != s.General.AutoStart) Autostart.Set(s.General.AutoStart);
        if (_modulesStarted) ApplyModules();
        RegisterHotkeys();
    }

    private void OnSuspendChanged(bool suspended)
    {
        foreach (var m in _modules.Where(m => m.IsRunning))
        {
            try
            {
                if (suspended) m.Suspend(); else m.Resume();
            }
            catch (Exception ex)
            {
                Log.Error($"Uyku/uyanma hatası: {m.DisplayName}", ex);
            }
        }
        Tray.SetTooltip(suspended ? TrayTooltip + " — uykuda" : TrayTooltip);
        if (suspended) MemoryTrimmer.Trim();
    }

    private void OnDisplayChanged()
    {
        // Monitör eklendi/çıkarıldı veya çözünürlük değişti: kısa gecikmeyle yeniden yerleştir
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _notch.Reposition();
            _dock.Reposition();
            TaskbarController.Reapply();
            Guard.Check();
        });
    }

    private static string TrayTooltip => $"GlassShell {Program.Version}";

    // ==================================================================== kısayollar
    private void RegisterHotkeys()
    {
        var s = Settings.Current;
        string sig = s.Notch.Hotkey + "|" + s.General.PanicHotkey;
        if (sig == _hotkeySignature) return;
        _hotkeySignature = sig;

        Tray.UnregisterAllHotkeys();
        Tray.RegisterHotkey(s.Notch.Hotkey, () => _notch.Toggle());
        Tray.RegisterHotkey(s.General.PanicHotkey, EmergencyExit);
    }

    // ==================================================================== tepsi menüsü
    private IReadOnlyList<TrayMenuItem> BuildTrayMenu()
    {
        var s = Settings.Current;
        return new[]
        {
            new TrayMenuItem("Ayarlar…", ShowSettings),
            TrayMenuItem.Separator,
            new TrayMenuItem("Dinamik Çentik", () => Settings.Update(x => x.Notch.Enabled = !x.Notch.Enabled), s.Notch.Enabled),
            new TrayMenuItem("Yüzen Dock", () => Settings.Update(x => x.Dock.Enabled = !x.Dock.Enabled), s.Dock.Enabled),
            new TrayMenuItem("Windows görev çubuğunu göster", () => Settings.Update(x =>
                x.Dock.TaskbarMode = x.Dock.TaskbarMode == TaskbarMode.Untouched ? TaskbarMode.Hidden : TaskbarMode.Untouched),
                s.Dock.TaskbarMode == TaskbarMode.Untouched || !s.Dock.Enabled, s.Dock.Enabled),
            new TrayMenuItem("Otomatik oyun modu", () => Settings.Update(x => x.General.GameModeEnabled = !x.General.GameModeEnabled), s.General.GameModeEnabled),
            new TrayMenuItem("Tümünü duraklat", () => Guard.ManualPause = !Guard.ManualPause, Guard.ManualPause),
            TrayMenuItem.Separator,
            new TrayMenuItem("Acil çıkış (her şeyi geri al)", EmergencyExit),
            new TrayMenuItem("Çıkış", () => ExitApp()),
        };
    }

    // ==================================================================== pencereler
    public void ToggleNotch() => _notch.Toggle();

    public void ShowSettings()
    {
        if (_exiting) return;
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(Settings);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                Settings.Flush();
                // Ayarlar penceresinin kullandığı belleği geri ver
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, MemoryTrimmer.Trim);
            };
            _settingsWindow.Show();
        }
        if (_settingsWindow.WindowState == WindowState.Minimized)
            _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    // ==================================================================== çıkış
    /// <summary>
    /// Acil Çıkış: tüm modülleri kapatır, Windows'a yapılan her değişikliği (görev çubuğu dahil)
    /// geri alır ve çıkar.
    /// </summary>
    public void EmergencyExit()
    {
        Log.Info("Acil çıkış istendi");
        ExitApp();
    }

    public void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        try
        {
            Settings.Flush();
            foreach (var m in _modules)
            {
                try { if (m.IsRunning) m.Stop(); }
                catch (Exception ex) { Log.Error($"Kapatma hatası: {m.DisplayName}", ex); }
            }
            _settingsWindow?.Close();
            Guard.Dispose();
            Media.Dispose();
            Tray.Dispose();
            _showSettingsWait?.Unregister(null);
            _quitWait?.Unregister(null);
        }
        finally
        {
            TaskbarController.Restore(); // ne olursa olsun görev çubuğu geri gelsin
            Log.Info("GlassShell kapandı");
            Shutdown();
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        ExitApp();
    }
}
