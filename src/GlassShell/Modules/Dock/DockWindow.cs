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

    // AppBar (ekranda yer ayırma)
    private int _appBarMsg;
    private bool _appBarRegistered;
    private string _appBarKey = "";
    private Native.RECT _appBarRect;
    private bool _appBarSet;
    private readonly DispatcherTimer _appBarDebounce;

    private bool _suspended;
    private bool _reserving;

    public DockWindow(WindowTracker tracker, MediaService media, AudioService audio, SystemStatus status, DockSettings settings)
    {
        _tracker = tracker;
        _media = media;
        _audio = audio;
        _status = status;
        _s = settings;
        Title = "GlassShell Dock";
        Topmost = true;
        SizeToContent = SizeToContent.Width;
        Height = settings.Height;

        _clockTimer = new DispatcherTimer(DispatcherPriority.Background);
        _clockTimer.Tick += (_, _) => UpdateClock();
        _appBarDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _appBarDebounce.Tick += (_, _) => { _appBarDebounce.Stop(); _appBarKey = ""; Reposition(); };

        // ------------------------------------------------------------ kabuk
        // Bulanık modda kenarlığı ve yuvarlak köşeyi Windows 11 (DWM) çizer; Ultra Performans'ta WPF.
        _shell = new Border { BorderThickness = new Thickness(Layered ? 1 : 0), Padding = new Thickness(10, 0, 14, 0) };
        _shell.SetResourceReference(Border.BackgroundProperty, "Glass.Surface");
        _shell.SetResourceReference(Border.BorderBrushProperty, "Glass.Stroke");
        _row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _shell.Child = _row;
        Content = _shell;

        // ------------------------------------------------------------ Başlat
        var start = new Button { Style = Ui.Style("DockItem"), ToolTip = "Başlat", Content = WindowsLogo(), Margin = new Thickness(0, 0, 2, 0) };
        start.Click += (_, _) => ShellNative.SendWinCombo();
        _row.Children.Add(start);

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
        var chevron = TrayButton("", "Gizli simgeler", TaskbarController.OpenHiddenIcons);
        _netButton = TrayButton("", "Ağ", () => ShellNative.SendWinCombo(0x41 /*A*/));
        _volButton = TrayButton(Glyph.Volume, "Ses", () => ShellNative.SendWinCombo(0x41));
        _volButton.MouseWheel += OnVolumeWheel;
        _volButton.MouseEnter += (_, _) => UpdateVolumeGlyph();
        _batButton = TrayButton("", "Pil", () => Ui.Launch("ms-settings:batterysaver"));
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
        _clockButton = new Button { Style = Ui.Style("DockItem"), Content = clock, Padding = new Thickness(8, 4, 8, 4), ToolTip = "Bildirimler ve takvim" };
        _clockButton.Click += (_, _) => ShellNative.SendWinCombo(0x4E /*N*/);
        _row.Children.Add(_clockButton);

        // ------------------------------------------------------------ olaylar
        _tracker.WindowsChanged += RebuildApps;
        _tracker.StateChanged += UpdateIndicators;
        _media.Changed += OnMediaChanged;
        _status.Changed += UpdateTray;
        SizeChanged += (_, _) => Reposition();
        SourceInitialized += (_, _) =>
        {
            if (HwndSource.FromHwnd(Handle) is { } src) src.AddHook(AppBarHook);
        };
        Loaded += (_, _) =>
        {
            _tracker.Refresh();
            RebuildApps();
            OnMediaChanged(_media.Current);
            UpdateTray();
            UpdateClock();
            Reposition();
        };
        Closed += (_, _) =>
        {
            _tracker.WindowsChanged -= RebuildApps;
            _tracker.StateChanged -= UpdateIndicators;
            _media.Changed -= OnMediaChanged;
            _status.Changed -= UpdateTray;
            _clockTimer.Stop();
            _appBarDebounce.Stop();
            UnregisterAppBar();
        };

        ApplyLayout(settings);
    }

    // ==================================================================== görünüm
    private static UIElement WindowsLogo()
    {
        var g = new UniformGrid { Rows = 2, Columns = 2, Width = 18, Height = 18 };
        for (int i = 0; i < 4; i++)
        {
            var r = new Rectangle { Margin = new Thickness(0.8), RadiusX = 1, RadiusY = 1 };
            r.SetResourceReference(Shape.FillProperty, "Glass.Accent");
            g.Children.Add(r);
        }
        return new Border { Width = 46, Height = 46, Child = g };
    }

    private static FrameworkElement Separator()
    {
        var b = new Border { Width = 1, Height = 26, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        b.SetResourceReference(Border.BackgroundProperty, "Glass.Stroke");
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
        // Not: s, App.Settings içindeki aynı nesne olabilir; önceki değeri ayrı alanda tutuyoruz.
        bool stopReserving = _reserving && !s.ReserveSpace;
        _reserving = s.ReserveSpace;
        _s = s;
        Height = s.Height;
        _shell.CornerRadius = new CornerRadius(ShellRadius(s.Height / 2));
        _mediaGroup.Visibility = s.ShowMedia && _media.Current.HasMedia ? Visibility.Visible : Visibility.Collapsed;
        _sepMedia.Visibility = _mediaGroup.Visibility;
        _trayGroup.Visibility = s.ShowTray ? Visibility.Visible : Visibility.Collapsed;
        _clockButton.Visibility = s.ShowClock ? Visibility.Visible : Visibility.Collapsed;
        _sepTray.Visibility = s.ShowTray || s.ShowClock ? Visibility.Visible : Visibility.Collapsed;

        foreach (var b in _buttons.Values) b.Configure(s.IconSize, s.Magnify);
        _appsSignature = ""; // sabitlenenler değişmiş olabilir
        if (IsLoaded) RebuildApps();

        if (stopReserving) UnregisterAppBar();
        _appBarKey = "";
        if (IsLoaded) Reposition();
    }

    // ==================================================================== konum ve şekil
    public void Reposition()
    {
        if (Handle == IntPtr.Zero || _suspended) return;
        var mon = Monitors.Get(_s.MonitorIndex);
        PlaceOnMonitor(mon, (m, pw, ph) =>
        {
            double scale = DpiScale;
            int margin = (int)Math.Round(_s.BottomMargin * scale);
            int bottom = _s.ReserveSpace
                ? ReserveBottom(m, ph + margin * 2).Bottom - margin
                : m.WorkArea.Bottom - margin;
            return (m.Bounds.Left + (m.Bounds.Width - pw) / 2, bottom - ph);
        });
    }

    // ==================================================================== AppBar (yer ayırma)
    /// <summary>
    /// Ekranın altında Dock kadar yer ayırır: maksimize pencereler Dock'un üstünde biter.
    /// Windows görev çubuğu görünürse Windows bizi otomatik olarak onun üstüne yerleştirir.
    /// </summary>
    private Native.RECT ReserveBottom(MonitorInfo m, int heightPx)
    {
        string key = $"{m.Device}|{m.Bounds.Left},{m.Bounds.Top},{m.Bounds.Right},{m.Bounds.Bottom}|{heightPx}";
        if (key == _appBarKey && _appBarRegistered) return _appBarRect;

        if (!_appBarRegistered)
        {
            _appBarMsg = (int)Native.RegisterWindowMessage("GlassShellDockAppBar");
            var reg = ShellNative.NewAppBarData(Handle);
            reg.uCallbackMessage = _appBarMsg;
            _appBarRegistered = ShellNative.SHAppBarMessage(ShellNative.ABM_NEW, ref reg) != UIntPtr.Zero;
            if (!_appBarRegistered)
            {
                Log.Info("AppBar kaydı yapılamadı; yer ayırmadan devam ediliyor");
                return m.WorkArea;
            }
        }

        var d = ShellNative.NewAppBarData(Handle);
        d.uEdge = ShellNative.ABE_BOTTOM;
        d.rc = new Native.RECT { Left = m.Bounds.Left, Right = m.Bounds.Right, Bottom = m.Bounds.Bottom, Top = m.Bounds.Bottom - heightPx };
        ShellNative.SHAppBarMessage(ShellNative.ABM_QUERYPOS, ref d);
        d.rc.Top = d.rc.Bottom - heightPx; // Windows alt kenarı yukarı taşımış olabilir; yüksekliği koru

        // Aynı alanı tekrar ayırmak Windows'un çalışma alanını yeniden hesaplatır (masaüstü simgeleri
        // yeniden dizilebilir). Yalnızca gerçekten değiştiyse gönder.
        bool same = _appBarRect.Left == d.rc.Left && _appBarRect.Top == d.rc.Top
                    && _appBarRect.Right == d.rc.Right && _appBarRect.Bottom == d.rc.Bottom;
        if (!same || !_appBarSet)
        {
            ShellNative.SHAppBarMessage(ShellNative.ABM_SETPOS, ref d);
            _appBarSet = true;
        }

        _appBarRect = d.rc;
        _appBarKey = key;
        return d.rc;
    }

    private void UnregisterAppBar()
    {
        if (!_appBarRegistered || Handle == IntPtr.Zero) return;
        var d = ShellNative.NewAppBarData(Handle);
        ShellNative.SHAppBarMessage(ShellNative.ABM_REMOVE, ref d);
        _appBarRegistered = false;
        _appBarSet = false;
        _appBarRect = default;
        _appBarKey = "";
    }

    /// <summary>Explorer yeniden başlayınca AppBar kayıtları silinir; yeniden kaydol.</summary>
    public void OnExplorerRestarted()
    {
        _appBarRegistered = false;
        _appBarSet = false;
        _appBarRect = default;
        _appBarKey = "";
        Reposition();
    }

    private IntPtr AppBarHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_appBarMsg != 0 && msg == _appBarMsg && wParam.ToInt32() == ShellNative.ABN_POSCHANGED)
        {
            _appBarDebounce.Stop();
            _appBarDebounce.Start();
            handled = true;
        }
        return IntPtr.Zero;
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
                    btn = new DockAppButton(a, _s.IconSize, _s.Magnify);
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
        }
    }
}
