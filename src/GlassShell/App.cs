using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using GlassShell.Core;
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
    private RegisteredWaitHandle? _showSettingsWait;

    public PerformanceGuard Guard { get; } = new();
    public MediaService Media { get; private set; } = null!;
    public AudioService Audio { get; } = new();
    public ClipboardHistory ClipboardHistory { get; } = new();
    public TrayHost Tray { get; private set; } = null!;

    private readonly List<IModule> _modules = new();
    private NotchModule _notch = null!;
    private SettingsWindow? _settingsWindow;
    private string _hotkeySignature = "";
    private string _themeSignature = "";
    private bool _exiting;

    public App(string[] args, EventWaitHandle showSettingsEvent)
    {
        Instance = this;
        _args = args;
        _showSettingsEvent = showSettingsEvent;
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
        Log.Info($"GlassShell başlıyor ({Environment.OSVersion}, {Environment.Version})");

        Settings = new SettingsService();
        Settings.Load();

        Ui.LoadStyles(this);
        ThemeManager.Apply(Settings.Current.Theme);

        // Kayıt defterindeki gerçek otomatik başlatma durumunu ayarla eşitle
        if (Autostart.IsEnabled() != Settings.Current.General.AutoStart)
            Autostart.Set(Settings.Current.General.AutoStart);

        // ---------------- servisler
        Media = new MediaService(Dispatcher);
        _ = Media.InitializeAsync();

        Tray = new TrayHost();
        Tray.ShowIcon("GlassShell");
        Tray.LeftClick += ShowSettings;
        Tray.ClipboardChanged += ClipboardHistory.OnClipboardUpdate;
        Tray.DisplayChanged += OnDisplayChanged;
        Tray.MenuFactory = BuildTrayMenu;

        // ---------------- modüller (Faz 2-3'te Dock ve Widget'lar buraya eklenecek)
        _notch = new NotchModule(Media, Audio, ClipboardHistory);
        _modules.Add(_notch);
        ApplyModules();

        // ---------------- oyun modu
        Guard.SuspendChanged += OnSuspendChanged;
        Guard.Start(Settings.Current.General);

        RegisterHotkeys();
        Settings.Changed += OnSettingsChanged;

        _showSettingsWait = ThreadPool.RegisterWaitForSingleObject(_showSettingsEvent,
            (_, _) => Dispatcher.InvokeAsync(ShowSettings), null, Timeout.Infinite, executeOnlyOnce: false);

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
        }
        Guard.Configure(s.General);
        if (Autostart.IsEnabled() != s.General.AutoStart) Autostart.Set(s.General.AutoStart);
        ApplyModules();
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
        Tray.SetTooltip(suspended ? "GlassShell — uykuda" : "GlassShell");
        if (suspended) MemoryTrimmer.Trim();
    }

    private void OnDisplayChanged()
    {
        // Monitör eklendi/çıkarıldı veya çözünürlük değişti: kısa gecikmeyle yeniden yerleştir
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _notch.Reposition();
            Guard.Check();
        });
    }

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
            new TrayMenuItem("Otomatik oyun modu", () => Settings.Update(x => x.General.GameModeEnabled = !x.General.GameModeEnabled), s.General.GameModeEnabled),
            new TrayMenuItem("Tümünü duraklat", () => Guard.ManualPause = !Guard.ManualPause, Guard.ManualPause),
            TrayMenuItem.Separator,
            new TrayMenuItem("Acil çıkış (her şeyi geri al)", EmergencyExit),
            new TrayMenuItem("Çıkış", () => ExitApp()),
        };
    }

    // ==================================================================== pencereler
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
    /// Acil Çıkış: tüm modülleri kapatır, Windows'a yapılan her değişikliği geri alır ve çıkar.
    /// (Faz 2'de: Windows görev çubuğunu tekrar görünür yapma burada olacak.)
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
        }
        finally
        {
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
