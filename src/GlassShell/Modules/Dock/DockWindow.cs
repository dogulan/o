using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using GlassShell.Core;
using GlassShell.Interop;
using GlassShell.Services;
using GlassShell.UI;

namespace GlassShell.Modules.FloatingDock;

/// <summary>
/// Ekranın alt ortasında yüzen, hap şeklinde cam görev çubuğu.
/// Soldan sağa: Başlat, Dosya Gezgini | sabit + açık uygulamalar | mini medya | tepsi özeti, saat.
/// </summary>
public sealed class DockWindow : GlassWindow
{
    private static readonly string ExplorerPath =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
    private static readonly CultureInfo Tr = new("tr-TR");

    private readonly WindowTracker _tracker;
    private readonly MediaService _media;
    private readonly AudioService _audio;
    private readonly SystemStatus _status;
    private readonly TrayIconsService _trayIcons;
    private TrayFlyout? _trayFlyout;
    private Button _chevron = null!;
    private DockSettings _s;

    private readonly Border _shell;
    private readonly StackPanel _row;
    private readonly StackPanel _apps;
    private readonly Dictionary<string, DockAppButton> _buttons = new();
    private readonly Dictionary<string, string> _shortcutTargets = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _runningOrder = new();
    private string _appsSignature = "";

    // Medya
    private readonly FrameworkElement _mediaGroup;
    private readonly Border _mediaCover;
    private readonly Button _mediaPlay;
    // Tepsi
    private readonly FrameworkElement _trayGroup;
    private readonly Button _netButton;
    private readonly Button _volButton;
    private readonly Button _batButton;
    // Saat
    private readonly Button _clockButton;
    private readonly TextBlock _time;
    private readonly TextBlock _date;
    private readonly DispatcherTimer _clockTimer;
    private readonly FrameworkElement _sepMedia;
    private readonly FrameworkElement _sepTray;

    private readonly Button _startButton;
    private readonly Border _startLogo;
    private readonly List<Button> _sizedButtons = new();

    private bool _suspended;
    private string _lastPlacement = "";
    private int _skipLogs;
    /// <summary>O an kullanılan gerçek yükseklik (DIP). Görev çubuğu şeridine sığmak için ayardan küçük olabilir.</summary>
    private double _h;

    public DockWindow(WindowTracker tracker, MediaService media, AudioService audio, SystemStatus status,
                      TrayIconsService trayIcons, DockSettings settings)
    {
        _trayIcons = trayIcons;
        _tracker = tracker;
        _media = media;
        _audio = audio;
        _status = status;
        _s = settings;
        Title = "GlassShell Dock";
        Topmost = true;
        SizeToContent = SizeToContent.Width;
        _h = settings.Height;
        Height = _h;

        _clockTimer = new DispatcherTimer(DispatcherPriority.Background);
        _clockTimer.Tick += (_, _) => UpdateClock();

        // ------------------------------------------------------------ kabuk
        // Bulanık modda kenarlığı ve yuvarlak köşeyi Windows 11 (DWM) çizer; Ultra Performans'ta WPF.
        _shell = new Border { BorderThickness = new Thickness(Layered ? 1 : 0), Padding = new Thickness(8, 0, 6, 0) };
        _shell.SetResourceReference(Border.BackgroundProperty, "Glass.Surface");
        _shell.SetResourceReference(Border.BorderBrushProperty, "Glass.Stroke");
        _row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _shell.Child = _row;
        Content = _shell;
        // Boş alana sağ tık: görev çubuğu menüsünün karşılığı
        _shell.MouseRightButtonUp += (_, e) => { if (!e.Handled) { e.Handled = true; ShowDockMenu(); } };

        // ------------------------------------------------------------ Başlat, Ara, Görev görünümü
        _startLogo = WindowsLogo();
        _startButton = new Button { Style = Ui.Style("DockItem"), ToolTip = "Başlat", Content = _startLogo };
        _startButton.Click += (_, _) => ShellNative.SendWinCombo();
        _row.Children.Add(_startButton);
        _row.Children.Add(Sized(TrayButton("\uE721", "Ara (Win+S)", () => ShellNative.SendWinCombo(0x53 /*S*/))));
        _row.Children.Add(Sized(TrayButton("\uE7C4", "Görev görünümü (Win+Tab)", () => ShellNative.SendWinCombo(0x09 /*Tab*/))));
        _row.Children.Add(Separator());

        // ------------------------------------------------------------ uygulamalar
        _apps = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _row.Children.Add(_apps);

        // ------------------------------------------------------------ medya
        _sepMedia = Separator();
        _row.Children.Add(_sepMedia);
        var mediaRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _mediaCover = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(7), Cursor = Cursors.Hand, Margin = new Thickness(2, 0, 2, 0) };
        _mediaCover.SetResourceReference(Border.BackgroundProperty, "Glass.Hover");
        _mediaCover.MouseLeftButtonUp += (_, _) => App.Instance.ToggleNotch();
        mediaRow.Children.Add(_mediaCover);
        _mediaPlay = Ui.IconButton(Glyph.Play, "Oynat / Duraklat", _media.PlayPause);
        _mediaPlay.Width = _mediaPlay.Height = 32;
        mediaRow.Children.Add(_mediaPlay);
        var next = Ui.IconButton(Glyph.Next, "Sonraki", _media.Next);
        next.Width = next.Height = 28;
        next.FontSize = 12;
        mediaRow.Children.Add(next);
        _mediaGroup = mediaRow;
        _row.Children.Add(_mediaGroup);

        // ------------------------------------------------------------ tepsi özeti
        _sepTray = Separator();
        _row.Children.Add(_sepTray);
        var tray = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _chevron = Sized(TrayButton("", "Gizli simgeler", ToggleTrayFlyout));
        var chevron = _chevron;
        _netButton = Sized(TrayButton("", "Ağ", () => ShellNative.SendWinCombo(0x41 /*A*/)));
        _volButton = Sized(TrayButton(Glyph.Volume, "Ses", () => ShellNative.SendWinCombo(0x41)));
        _volButton.MouseWheel += OnVolumeWheel;
        _volButton.MouseEnter += (_, _) => UpdateVolumeGlyph();
        _batButton = Sized(TrayButton("", "Pil", () => Ui.Launch("ms-settings:batterysaver")));
        tray.Children.Add(chevron);
        tray.Children.Add(_netButton);
        tray.Children.Add(_volButton);
        tray.Children.Add(_batButton);
        _trayGroup = tray;
        _row.Children.Add(_trayGroup);

        // ------------------------------------------------------------ saat
        var clock = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        _time = Ui.Text("", 13, FontWeights.SemiBold);
        _time.HorizontalAlignment = HorizontalAlignment.Right;
        _date = Ui.Text("", 11, null, "Glass.FgDim");
        _date.HorizontalAlignment = HorizontalAlignment.Right;
        clock.Children.Add(_time);
        clock.Children.Add(_date);
        _clockButton = new Button { Style = Ui.Style("DockItem"), Content = clock, Padding = new Thickness(8, 0, 8, 0), ToolTip = "Bildirimler ve takvim" };
        _clockButton.Click += (_, _) => ShellNative.SendWinCombo(0x4E /*N*/);
        _row.Children.Add(_clockButton);

        // ------------------------------------------------------------ masaüstünü göster (sağ uç)
        var showDesktop = new Button { Style = Ui.Style("DockItem"), Width = 10, Margin = new Thickness(4, 6, 0, 6), ToolTip = "Masaüstünü göster" };
        showDesktop.Content = new Border { Width = 1.5, Height = 18, Background = null };
        ((Border)showDesktop.Content).SetResourceReference(Border.BackgroundProperty, "Glass.Stroke");
        showDesktop.Click += (_, _) => ShellNative.SendWinCombo(0x44 /*D*/);
        _row.Children.Add(showDesktop);

        // ------------------------------------------------------------ olaylar
        _tracker.WindowsChanged += RebuildApps;
        _tracker.StateChanged += UpdateIndicators;
        _media.Changed += OnMediaChanged;
        _status.Changed += UpdateTray;
        SizeChanged += (_, _) => Reposition();
        SourceInitialized += (_, _) => Safe("yerleşim (hwnd)", Reposition);
        ContentRendered += (_, _) => Safe("yerleşim (ilk çizim)", Reposition);
        LocationChanged += (_, _) => { if (!IsSyncingPosition && IsLoaded) Dispatcher.BeginInvoke(DispatcherPriority.Background, Reposition); };
        Loaded += (_, _) =>
        {
            Log.Info("Dock yüklendi");
            // Her adım ayrı korunur: bir alt sistemin hatası Dock'un yerleşmesini engellemesin.
            Safe("yerleşim", Reposition);
            Safe("pencereler", () => { _tracker.Refresh(); RebuildApps(); });
            Safe("medya", () => OnMediaChanged(_media.Current));
            Safe("tepsi", UpdateTray);
            Safe("saat", UpdateClock);
            Safe("yerleşim", Reposition);
        };
        Closed += (_, _) =>
        {
            _tracker.WindowsChanged -= RebuildApps;
            _tracker.StateChanged -= UpdateIndicators;
            _media.Changed -= OnMediaChanged;
            _status.Changed -= UpdateTray;
            _clockTimer.Stop();
            _trayFlyout?.Close();
        };

        ApplyLayout(settings);
    }

    private static void Safe(string what, Action a)
    {
        try { a(); }
        catch (Exception ex) { Log.Error($"Dock: {what} hatası", ex); }
    }

    // ==================================================================== görünüm
    private static Border WindowsLogo()
    {
        var g = new UniformGrid { Rows = 2, Columns = 2, Width = 18, Height = 18 };
        for (int i = 0; i < 4; i++)
        {
            var r = new Rectangle { Margin = new Thickness(0.8), RadiusX = 1, RadiusY = 1 };
            r.SetResourceReference(Shape.FillProperty, "Glass.Accent");
            g.Children.Add(r);
        }
        return new Border { Width = 40, Height = 40, Child = g };
    }

    private static FrameworkElement Separator()
    {
        var b = new Border { Width = 1, Height = 26, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        b.SetResourceReference(Border.BackgroundProperty, "Glass.Stroke");
        return b;
    }

    /// <summary>Yüksekliği Dock yüksekliğine göre ayarlanacak düğmeleri kaydeder.</summary>
    private Button Sized(Button b)
    {
        _sizedButtons.Add(b);
        return b;
    }

    private static Button TrayButton(string glyph, string tip, Action click)
    {
        var b = Ui.IconButton(glyph, tip, click);
        b.Width = 30;
        b.Height = 34;
        b.FontSize = 14;
        return b;
    }

    public void ApplyLayout(DockSettings s)
    {
        _s = s;
        _mediaGroup.Visibility = s.ShowMedia && _media.Current.HasMedia ? Visibility.Visible : Visibility.Collapsed;
        _sepMedia.Visibility = _mediaGroup.Visibility;
        _trayGroup.Visibility = s.ShowTray ? Visibility.Visible : Visibility.Collapsed;
        _clockButton.Visibility = s.ShowClock ? Visibility.Visible : Visibility.Collapsed;
        _sepTray.Visibility = s.ShowTray || s.ShowClock ? Visibility.Visible : Visibility.Collapsed;

        _appsSignature = ""; // sabitlenenler değişmiş olabilir
        ApplySize(ComputeHeight());
        if (IsLoaded)
        {
            RebuildApps();
            Reposition();
        }
    }

    // ==================================================================== boyut ve konum
    private double ComputeHeight() => Math.Round(Math.Clamp(_s.Height, 36, 80));

    /// <summary>Tüm öğeleri verilen Dock yüksekliğine göre ölçekler.</summary>
    private void ApplySize(double h)
    {
        _h = h;
        Height = h;
        _shell.CornerRadius = new CornerRadius(ShellRadius(h / 2));
        double item = h - 8;                                    // düğme yüksekliği
        double icon = IconSize;
        _startLogo.Width = _startLogo.Height = item;
        foreach (var b in _sizedButtons) b.Height = Math.Min(36, item);
        _mediaCover.Width = _mediaCover.Height = Math.Min(32, item - 6);
        _mediaPlay.Width = _mediaPlay.Height = Math.Min(34, item - 2);
        _clockButton.Height = item;
        bool compact = item < 40;
        _time.FontSize = compact ? 12 : 13;
        _date.FontSize = compact ? 10.5 : 11;
        foreach (var b in _buttons.Values) b.Configure(icon, item, _s.Magnify);
    }

    private double IconSize => Math.Min(_s.IconSize, _h - 18);
    private double ItemHeight => _h - 8;

    /// <summary>
    /// Dock ekranın alt ortasında, alttan boşluklu yüzer. Windows görev çubuğu gizliyken ekranın
    /// en altını, görünürken görev çubuğunun üstünü baz alır. Windows'un çalışma alanına dokunulmaz.
    /// </summary>
    public void Reposition()
    {
        if (Handle == IntPtr.Zero || _suspended)
        {
            if (_skipLogs++ < 5) Log.Info($"Dock yerleşimi atlandı (handle={(Handle != IntPtr.Zero)}, uyku={_suspended})");
            return;
        }
        var mon = Monitors.Get(_s.MonitorIndex);
        int tx = 0, ty = 0;
        PlaceOnMonitor(mon, (m, pw, ph) =>
        {
            int margin = (int)Math.Round(_s.BottomMargin * DpiScale);
            int bottom = TaskbarController.IsHidden ? m.Bounds.Bottom : m.WorkArea.Bottom;
            tx = m.Bounds.Left + (m.Bounds.Width - pw) / 2;
            ty = bottom - margin - ph;
            return (tx, ty);
        });
        Native.GetWindowRect(Handle, out var r);
        string placed = $"{r.Left},{r.Top} {r.Width}x{r.Height}";
        if (placed != _lastPlacement)
        {
            _lastPlacement = placed;
            Log.Info(r.Left == tx && r.Top == ty
                ? $"Dock yerleşti: {placed}"
                : $"Dock yerleşimi beklenenden farklı: hedef {tx},{ty}, gerçek {placed}");
        }
        _trayFlyout?.Close();
    }

    private void ToggleTrayFlyout()
    {
        if (_trayFlyout is not null)
        {
            _trayFlyout.Close();
            return;
        }
        var topLeft = _chevron.PointToScreen(new Point(0, 0));
        var bottomRight = _chevron.PointToScreen(new Point(_chevron.ActualWidth, _chevron.ActualHeight));
        // Panel Dock'un üst kenarına göre açılsın (düğmenin değil)
        Native.GetWindowRect(Handle, out var dock);
        var anchor = new Rect(topLeft.X, dock.Top, bottomRight.X - topLeft.X, dock.Height);
        _trayFlyout = new TrayFlyout(_trayIcons);
        _trayFlyout.Closed += (_, _) => _trayFlyout = null;
        _trayFlyout.ShowAbove(anchor);
    }

    /// <summary>Explorer yeniden başladı: görev çubuğu yeniden oluştu (TaskbarController tekrar gizler).</summary>
    public void OnExplorerRestarted() => Reposition();

    private void ShowDockMenu()
    {
        App.Instance.Tray.ShowMenu(new List<TrayMenuItem>
        {
            new("Görev Yöneticisi", () => Ui.Launch("taskmgr.exe")),
            new("Windows ayarları", () => Ui.Launch("ms-settings:")),
            TrayMenuItem.Separator,
            new("GlassShell ayarları…", () => App.Instance.ShowSettings()),
            new("Windows görev çubuğunu geri getir", () => App.Settings.Update(x => x.Dock.TaskbarMode = TaskbarMode.Untouched),
                Enabled: TaskbarController.IsHidden),
        });
    }

    // ==================================================================== uygulamalar
    private void RebuildApps()
    {
        if (_suspended) return;
        var apps = BuildAppList();
        string sig = string.Join("|", apps.Select(a => a.Key));

        if (sig != _appsSignature)
        {
            _appsSignature = sig;
            _apps.Children.Clear();
            var used = new HashSet<string>();
            bool sepAdded = false;
            foreach (var a in apps)
            {
                // Sabit + sabitlenmişlerden sonra, yalnızca çalışanlardan önce ince ayraç
                if (!sepAdded && !a.Fixed && !a.IsPinned && _apps.Children.Count > 0)
                {
                    _apps.Children.Add(Separator());
                    sepAdded = true;
                }
                if (!_buttons.TryGetValue(a.Key, out var btn))
                {
                    btn = new DockAppButton(a, IconSize, ItemHeight, _s.Magnify);
                    btn.Click += (s, _) => OnAppClick(((DockAppButton)s!).App);
                    btn.MouseRightButtonUp += (s, e) => { e.Handled = true; ShowAppMenu(((DockAppButton)s!).App); };
                    btn.PreviewMouseDown += (s, e) =>
                    {
                        if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; Launch(((DockAppButton)s!).App); }
                    };
                    _buttons[a.Key] = btn;
                }
                else
                {
                    btn.SetApp(a);
                }
                used.Add(a.Key);
                _apps.Children.Add(btn);
            }
            foreach (var k in _buttons.Keys.Where(k => !used.Contains(k)).ToList()) _buttons.Remove(k);
        }
        else
        {
            foreach (var a in apps)
                if (_buttons.TryGetValue(a.Key, out var btn)) btn.SetApp(a);
        }
        UpdateIndicators();
    }

    private List<DockApp> BuildAppList()
    {
        var list = new List<DockApp>();
        var byKey = new Dictionary<string, DockApp>(StringComparer.OrdinalIgnoreCase);

        var explorer = new DockApp { Key = ExplorerPath.ToLowerInvariant(), ExePath = ExplorerPath, Name = "Dosya Gezgini", Fixed = true };
        list.Add(explorer);
        byKey[explorer.Key] = explorer;

        foreach (var pin in _s.Pinned ?? new List<string>())
        {
            string target = pin.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ResolveCached(pin) : pin;
            string key = (target.Length > 0 ? target : pin).ToLowerInvariant();
            if (byKey.ContainsKey(key)) continue;
            var app = new DockApp
            {
                Key = key,
                PinPath = pin,
                ExePath = target.Length > 0 ? target : null,
                Name = pin.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    ? System.IO.Path.GetFileNameWithoutExtension(pin)
                    : IconCache.DisplayName(pin),
            };
            list.Add(app);
            byKey[key] = app;
        }

        // Çalışan uygulamalar: sıralama, ilk görülme sırasına göre sabit kalır (her etkinleştirmede zıplamasın)
        var running = new Dictionary<string, DockApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in _tracker.Windows)
        {
            string key = w.ExePath.ToLowerInvariant();
            if (byKey.TryGetValue(key, out var existing))
            {
                existing.Windows.Add(w.Hwnd);
                continue;
            }
            if (!running.TryGetValue(key, out var app))
            {
                app = new DockApp { Key = key, ExePath = w.ExePath, Name = IconCache.DisplayName(w.ExePath) };
                running[key] = app;
                if (!_runningOrder.Contains(key)) _runningOrder.Add(key);
            }
            app.Windows.Add(w.Hwnd);
        }
        _runningOrder.RemoveAll(k => !running.ContainsKey(k));
        foreach (var k in _runningOrder) list.Add(running[k]);
        return list;
    }

    private string ResolveCached(string lnk)
    {
        if (!_shortcutTargets.TryGetValue(lnk, out var t))
        {
            t = IconCache.ResolveShortcut(lnk);
            _shortcutTargets[lnk] = t;
        }
        return t;
    }

    private void UpdateIndicators()
    {
        if (_suspended) return;
        IntPtr fg = _tracker.Foreground;
        foreach (var b in _buttons.Values)
        {
            bool active = b.App.Windows.Contains(fg);
            bool flashing = b.App.Windows.Any(_tracker.IsFlashing);
            b.UpdateState(active, flashing);
        }
    }

    private void OnAppClick(DockApp app)
    {
        if (!app.IsRunning)
        {
            Launch(app);
            return;
        }

        IntPtr fg = Native.GetForegroundWindow();
        var stable = app.Windows.OrderBy(h => h.ToInt64()).ToList();
        int idx = stable.IndexOf(fg);
        if (idx >= 0)
        {
            // Zaten öndeyse: tek pencereyse küçült, birden fazlaysa sıradakine geç
            if (stable.Count == 1) WindowTracker.Minimize(fg);
            else WindowTracker.Activate(stable[(idx + 1) % stable.Count]);
        }
        else
        {
            var recent = app.Windows.OrderByDescending(_tracker.LastActive).First();
            WindowTracker.Activate(recent);
        }
    }

    private static void Launch(DockApp app)
    {
        var path = app.Fixed ? "explorer.exe" : app.LaunchPath;
        if (!string.IsNullOrEmpty(path)) Ui.Launch(path);
    }

    private void ShowAppMenu(DockApp app)
    {
        var items = new List<TrayMenuItem>
        {
            new(app.Name, null, Enabled: false),
            TrayMenuItem.Separator,
            new(app.IsRunning ? "Yeni pencere aç" : "Başlat", () => Launch(app)),
        };
        if (!app.Fixed)
        {
            if (app.IsPinned)
                items.Add(new("Dock'tan kaldır", () => Unpin(app)));
            else if (app.ExePath is not null)
                items.Add(new("Dock'a sabitle", () => Pin(app.ExePath)));
        }
        if (app.IsRunning)
        {
            items.Add(TrayMenuItem.Separator);
            items.Add(new(app.Windows.Count > 1 ? $"Tüm pencereleri kapat ({app.Windows.Count})" : "Pencereyi kapat",
                () => { foreach (var h in app.Windows) WindowTracker.Close(h); }));
        }
        App.Instance.Tray.ShowMenu(items);
    }

    private static void Pin(string path) => App.Settings.Update(s =>
    {
        s.Dock.Pinned ??= new List<string>();
        if (!s.Dock.Pinned.Contains(path, StringComparer.OrdinalIgnoreCase)) s.Dock.Pinned.Add(path);
    });

    private static void Unpin(DockApp app) => App.Settings.Update(s =>
        s.Dock.Pinned?.RemoveAll(p => string.Equals(p, app.PinPath, StringComparison.OrdinalIgnoreCase)));

    // ==================================================================== medya
    private void OnMediaChanged(MediaSnapshot m)
    {
        if (_suspended) return;
        bool show = _s.ShowMedia && m.HasMedia;
        _mediaGroup.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        _sepMedia.Visibility = _mediaGroup.Visibility;
        if (!show) return;

        _mediaPlay.Content = m.IsPlaying ? Glyph.Pause : Glyph.Play;
        _mediaCover.ToolTip = string.IsNullOrEmpty(m.Artist) ? m.Title : $"{m.Title}\n{m.Artist}";
        if (m.Cover is not null)
        {
            var b = new ImageBrush(m.Cover) { Stretch = Stretch.UniformToFill };
            b.Freeze();
            _mediaCover.Background = b;
            _mediaCover.Child = null;
        }
        else
        {
            _mediaCover.SetResourceReference(Border.BackgroundProperty, "Glass.Hover");
            _mediaCover.Child = Ui.Icon(Glyph.Music, 13, "Glass.FgDim");
        }
    }

    // ==================================================================== tepsi
    private void UpdateTray()
    {
        if (_suspended) return;
        (_netButton.Content, _netButton.ToolTip) = _status.Network switch
        {
            NetworkKind.Wifi => ("", "Wi-Fi bağlı"),
            NetworkKind.Ethernet => ("", "Ethernet bağlı"),
            NetworkKind.Other => ("", "Bağlı"),
            _ => ("", "İnternet bağlantısı yok"),
        };

        _batButton.Visibility = _status.HasBattery ? Visibility.Visible : Visibility.Collapsed;
        if (_status.HasBattery)
        {
            int level = Math.Clamp(_status.BatteryPercent / 10, 0, 10);
            // Segoe ikonları: Battery0..9 = E850..E859, Battery10 = E83F;
            // şarj olurken BatteryCharging0..9 = EBAB..EBB4, dolu ve şarjda = E83E
            int code = level == 10
                ? (_status.Charging ? 0xE83E : 0xE83F)
                : (_status.Charging ? 0xEBAB : 0xE850) + level;
            _batButton.Content = ((char)code).ToString();
            _batButton.ToolTip = $"Pil: %{_status.BatteryPercent}{(_status.Charging ? " (şarj oluyor)" : "")}";
        }
        UpdateVolumeGlyph();
    }

    private void UpdateVolumeGlyph()
    {
        float v = _audio.GetVolume();
        bool muted = _audio.GetMute();
        _volButton.Content = muted || v == 0 ? Glyph.Mute : v < 0.33 ? "" : v < 0.66 ? "" : "";
        _volButton.ToolTip = v < 0 ? "Ses cihazı yok" : $"Ses: %{Math.Round(v * 100)}  (tekerlekle ayarla)";
    }

    private void OnVolumeWheel(object sender, MouseWheelEventArgs e)
    {
        float v = _audio.GetVolume();
        if (v < 0) return;
        _audio.SetVolume(v + (e.Delta > 0 ? 0.02f : -0.02f));
        if (_audio.GetMute() && e.Delta > 0) _audio.SetMute(false);
        UpdateVolumeGlyph();
        e.Handled = true;
    }

    // ==================================================================== saat
    private void UpdateClock()
    {
        var now = DateTime.Now;
        _time.Text = now.ToString("HH:mm", Tr);
        _date.Text = now.ToString("d MMM ddd", Tr);
        _clockTimer.Interval = TimeSpan.FromMilliseconds(60_000 - now.Second * 1000 - now.Millisecond + 50);
        if (!_suspended) _clockTimer.Start();
    }

    // ==================================================================== uyku
    public void SetSuspended(bool suspended)
    {
        if (_suspended == suspended) return;
        _suspended = suspended;
        if (suspended)
        {
            _clockTimer.Stop();
            _trayFlyout?.Close();
            Hide();
        }
        else
        {
            Show();
            _appsSignature = "";
            RebuildApps();
            OnMediaChanged(_media.Current);
            UpdateTray();
            UpdateClock();
            Reposition();
            // Gizliyken içerik değişmiş olabilir; düzen tamamlanınca bir kez daha ortala
            Dispatcher.BeginInvoke(DispatcherPriority.Background, Reposition);
        }
    }
}
