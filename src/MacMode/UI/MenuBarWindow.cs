using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MacMode.Interop;
using MacMode.Sys;
using ShapePath = System.Windows.Shapes.Path;

namespace MacMode.UI;

/// <summary>Ekranın üstündeki sabit menü çubuğu. Her monitörde bir tane.</summary>
internal sealed class MenuBarWindow : ShellWindow
{
    public const double BarHeight = 28;
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly uint TaskbarCreated = Native.RegisterWindowMessage("TaskbarCreated"), ShellHook = Native.RegisterWindowMessage("SHELLHOOK");

    private readonly MonitorInfo _monitor;
    private readonly Engine _engine;
    public string Device => _monitor.Device;
    private readonly StackPanel _left = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
    private readonly StackPanel _right = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBlock _appName, _clock;
    private readonly Border _battery, _wifi;
    private readonly Border? _bluetooth, _volume;
    private readonly List<(Border Item, Action Open)> _menus = [];
    private readonly Brush _ink;
    private readonly RECT _bounds;

    /// <summary>Explorer yeniden başladı ya da bir AppBar bildirimi geldi.</summary>
    public event Action? ExplorerRestarted;
    public event Action? AppBarMoved;

    public MenuBarWindow(MonitorInfo m, Engine engine) : base(activatable: false, perPixelAlpha: true)
    {
        (_monitor, _engine) = (m, engine);
        _bounds = new RECT(m.Bounds.Left, m.Bounds.Top, m.Bounds.Right, m.Bounds.Top + m.Px(BarHeight));
        var light = Glass.Luminance(m, _bounds) > 0.62;
        var set = engine.Settings;
        _ink = light ? Theme.B(0xE0000000) : Theme.B(0xF2FFFFFF);

        _appName = Label("Finder", FontWeights.Bold);
        _clock = Label("", FontWeights.Medium);
        _clock.FontFeature();

        var apple = new ShapePath { Data = Theme.AppleLogo, Fill = _ink, Stretch = Stretch.Uniform, Height = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) };
        AddMenu(apple, AppleMenu, "Apple menüsü", 12);
        AddMenu(_appName, AppMenu, "Uygulama menüsü");
        AddMenu(Label("Dosya"), FileMenu, "Dosya");
        AddMenu(Label("Düzenle"), EditMenu, "Düzenle");
        AddMenu(Label("Görünüm"), ViewMenu, "Görünüm");
        AddMenu(Label("Pencere"), WindowMenu, "Pencere");

        if (set.MenuBluetooth) _bluetooth = AddStatus("Bluetooth", BluetoothMenu);
        if (set.MenuSound) _volume = AddStatus("Ses", () => ControlCenter.Toggle(_monitor, _engine, this, RightAnchor));
        _battery = AddStatus("Pil", BatteryMenu);
        _wifi = AddStatus("Wi-Fi", WifiMenu);
        if (set.MenuSpotlight) AddStatus("Spotlight", () => _engine.ToggleSpotlight(_monitor)).Child = Glyph.Make("search", 16, _ink);
        AddStatus("Kontrol Merkezi", () => ControlCenter.Toggle(_monitor, _engine, this, RightAnchor)).Child = Glyph.Make("control", 17, _ink);
        AddStatus("Siri", () => _engine.ToggleSiri(_monitor)).Child = Glyph.Make("siri", 18, _ink);
        Border when = null!;
        when = AddStatus("Tarih ve saat", () => NotificationCenter.Toggle(_monitor, _engine, when));
        when.Child = _clock;

        var dock = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(_right, Dock.Right);
        dock.Children.Add(_right);
        dock.Children.Add(_left);
        var slide = new TranslateTransform(0, -BarHeight);
        IsVisibleChanged += (_, _) => { if (IsVisible) Frames.Run(320, t => slide.Y = -BarHeight * (1 - Frames.EaseOut(t))); };
        // macOS 27: çubuk tümüyle saydamdır; boş yerleri yine de tıklamayı alır
        var bar = new Grid { RenderTransform = slide, Background = Theme.B(0x01000000) };
        if (set.MenuBarBackground)
        {
            bar.Children.Add(new Border { Background = Glass.ForRegion(m, _bounds) });
            bar.Children.Add(new Border { Background = light ? Theme.B(0x59FFFFFF) : Theme.B(0x38000000) });
        }
        bar.Children.Add(dock);
        Content = bar;
        RefreshStatus();
        RefreshApp();
        RefreshClock();
        Place(_bounds);
        if (m.Primary) Native.RegisterShellHookWindow(Hwnd); // yanıp sönen pencereler
    }

    protected override void OnClosed(EventArgs e) { Native.DeregisterShellHookWindow(Hwnd); base.OnClosed(e); }

    private int RightAnchor => _monitor.Bounds.Right - _monitor.Px(8);
    private int MenuTop => _bounds.Bottom + _monitor.Px(3);

    private TextBlock Label(string s, FontWeight? w = null) => Ui.Text(s, 13, _ink, w ?? FontWeights.Medium);

    private Border Item(UIElement child, string name, double pad)
    {
        var b = new HitBorder { Child = child, Padding = new Thickness(pad, 0, pad, 0), Margin = new Thickness(0, 2.5, 0, 2.5), CornerRadius = new CornerRadius(11), Background = Brushes.Transparent };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        return b;
    }

    private void AddMenu(UIElement child, Func<IEnumerable<MenuEntry>> entries, string name, double pad = 10)
    {
        var item = Item(child, name, pad);
        var index = _menus.Count;
        void Open()
        {
            var x = (int)item.PointToScreen(new Point(0, 0)).X;
            MacMenu.Show(_monitor, item, entries(), x, MenuTop, navigate: d => _menus[(index + d + _menus.Count) % _menus.Count].Open());
        }
        _menus.Add((item, Open));
        Wire(item, Open);
        // Bir menü açıkken komşu başlığın üzerine gelmek o menüye geçirir
        item.MouseEnter += (_, _) => { if (Popover.CurrentOwner is Border o && o != item && _menus.Any(m => m.Item == o)) Open(); };
        _left.Children.Add(item);
    }

    private Border AddStatus(string name, Action open)
    {
        var item = Item(new Border(), name, 7);
        Wire(item, open);
        _right.Children.Add(item);
        return item;
    }

    private Border AddStatus(string name, Func<IEnumerable<MenuEntry>> entries)
    {
        Border item = null!;
        item = AddStatus(name, () => MacMenu.Show(_monitor, item, entries(), (int)item.PointToScreen(new Point(item.ActualWidth, 0)).X, MenuTop, alignRight: true));
        return item;
    }

    private static void Wire(Border item, Action open) => item.MouseLeftButtonDown += (_, e) =>
    {
        e.Handled = true;
        if (Popover.CurrentOwner == item) Popover.CloseCurrent(); else open();
    };

    /// <summary>Açık menünün başlığını vurgular.</summary>
    public void RefreshHighlight()
    {
        foreach (var b in _left.Children.OfType<Border>().Concat(_right.Children.OfType<Border>()))
            b.Background = Popover.CurrentOwner == b ? Theme.B(0x40FFFFFF) : Brushes.Transparent;
    }

    public void RefreshClock() => _clock.Text = DateTime.Now.ToString("d MMM ddd  HH:mm", Tr);

    public void RefreshApp()
    {
        _appName.Text = _engine.ActiveAppName;
        if (_appName.Parent is { } item) System.Windows.Automation.AutomationProperties.SetName(item, _engine.ActiveAppName + " menüsü");
    }

    public void RefreshStatus()
    {
        var s = _engine.Status;
        if (_bluetooth != null)
        {
            _bluetooth.Visibility = s.HasBluetooth ? Visibility.Visible : Visibility.Collapsed;
            _bluetooth.Child = Glyph.Make("bluetooth", 16, _ink);
            _bluetooth.Opacity = s.BluetoothOn ? 1 : .4;
        }
        if (_volume != null)
        {
            _volume.Visibility = s.Audio.Available ? Visibility.Visible : Visibility.Collapsed;
            _volume.Child = Glyph.Make(s.Audio.Muted || s.Audio.Level < .005 ? "mute" : "speaker", 18, _ink);
        }

        _battery.Visibility = s.Battery != null ? Visibility.Visible : Visibility.Collapsed;
        if (s.Battery is { } b) _battery.Child = Glyph.Battery(b, s.Charging, _ink, _engine.Settings.BatteryPercent);
        _wifi.Child = s.HasWifi ? Glyph.Wifi(18, _ink, s.WifiBars, s.WifiOn) : Glyph.Make(s.Wired ? "ethernet" : "globe", 17, _ink);
        _wifi.Opacity = s.HasWifi || s.Wired ? 1 : .45;
    }

    // ---- Menüler ----

    private IEnumerable<MenuEntry> AppleMenu() =>
    [
        new("Bu Mac Hakkında", () => AboutWindow.Open(_monitor, _engine)),
        MenuEntry.Separator,
        new("Sistem Ayarları…", () => Power.Open("ms-settings:")),
        new("App Store…", () => Power.Open("ms-windows-store:")),
        new("Mac Mode Ayarları…", _engine.OpenSettings),
        MenuEntry.Separator,
        new("Uygulamayı Çıkmaya Zorla…", () => Power.Open("taskmgr.exe"), "Ctrl+Shift+Esc"),
        MenuEntry.Separator,
        new("Uyku", Power.Sleep),
        new("Yeniden Başlat…", () => AlertWindow.Ask(_monitor, "Bilgisayarı yeniden başlatmak istediğinizden emin misiniz?", "Kaydedilmemiş çalışmalarınızı kaydedin. Windows önce eski hâline getirilir.", "Yeniden Başlat", Power.Restart)),
        new("Sistemi Kapat…", () => AlertWindow.Ask(_monitor, "Bilgisayarı kapatmak istediğinizden emin misiniz?", "Kaydedilmemiş çalışmalarınızı kaydedin. Windows önce eski hâline getirilir.", "Kapat", Power.ShutDown)),
        MenuEntry.Separator,
        new("Ekranı Kilitle", Power.Lock, "Win+L"),
        new("Oturumu Kapat…", () => AlertWindow.Ask(_monitor, "Oturumu kapatmak istediğinizden emin misiniz?", "Açık uygulamalar kapatılır.", "Oturumu Kapat", Power.SignOut)),
        MenuEntry.Separator,
        new("Windows Moduna Dön", () => _engine.RequestExit("Apple menüsü"), "Ctrl+Shift+Alt+W"),
    ];

    private IntPtr Target => _engine.Tracker.Active;
    private bool HasWindow => Target != IntPtr.Zero;

    private IEnumerable<MenuEntry> AppMenu()
    {
        var name = _engine.ActiveAppName;
        var h = Target;
        return
        [
            new($"{name} Hakkında", () => Power.Open("ms-settings:appsfeatures"), Enabled: HasWindow),
            MenuEntry.Separator,
            new($"{name} Uygulamasını Gizle", () => _engine.HideActiveApp(), Enabled: HasWindow),
            new("Diğerlerini Gizle", () => _engine.HideOthers(), Enabled: HasWindow),
            new("Tümünü Göster", () => Native.SendKeys(0x5B, 0x10, 'M'), "Win+Shift+M"),
            MenuEntry.Separator,
            new($"{name} Uygulamasından Çık", () => _engine.QuitActiveApp(), "Alt+F4", Enabled: h != IntPtr.Zero),
        ];
    }

    /// <summary>Tuş gönderen komut: hedef pencere hâlâ etkinse çalışır.</summary>
    private MenuEntry Key(string title, string hint, params ushort[] keys)
    {
        var h = Target;
        return new(title, () =>
        {
            if (h != IntPtr.Zero && Native.GetForegroundWindow() != h) WindowTracker.Activate(h);
            Native.SendKeys(keys);
        }, hint, HasWindow);
    }

    private IEnumerable<MenuEntry> FileMenu()
    {
        var h = Target;
        return
        [
            HasWindow ? Key("Yeni Pencere", "Ctrl+N", 0x11, 'N') : new("Yeni Finder Penceresi", () => Power.Open("explorer.exe")),
            Key("Yeni Sekme", "Ctrl+T", 0x11, 'T'),
            Key("Aç…", "Ctrl+O", 0x11, 'O'),
            MenuEntry.Separator,
            new("Pencereyi Kapat", () => WindowTracker.CloseWindow(h), "Alt+F4", HasWindow),
            Key("Kaydet", "Ctrl+S", 0x11, 'S'),
            Key("Farklı Kaydet…", "Ctrl+Shift+S", 0x11, 0x10, 'S'),
            MenuEntry.Separator,
            Key("Yazdır…", "Ctrl+P", 0x11, 'P'),
        ];
    }

    private IEnumerable<MenuEntry> EditMenu() =>
    [
        Key("Geri Al", "Ctrl+Z", 0x11, 'Z'),
        Key("Yinele", "Ctrl+Y", 0x11, 'Y'),
        MenuEntry.Separator,
        Key("Kes", "Ctrl+X", 0x11, 'X'),
        Key("Kopyala", "Ctrl+C", 0x11, 'C'),
        Key("Yapıştır", "Ctrl+V", 0x11, 'V'),
        Key("Tümünü Seç", "Ctrl+A", 0x11, 'A'),
        MenuEntry.Separator,
        Key("Bul…", "Ctrl+F", 0x11, 'F'),
        new("Emoji ve Simgeler", () => Native.SendKeys(0x5B, 0xBE), "Win+."),
    ];

    private IEnumerable<MenuEntry> ViewMenu() =>
    [
        Key("Yenile", "F5", 0x74),
        MenuEntry.Separator,
        Key("Büyüt", "Ctrl++", 0x11, 0xBB),
        Key("Küçült", "Ctrl+-", 0x11, 0xBD),
        Key("Gerçek Boyut", "Ctrl+0", 0x11, '0'),
        MenuEntry.Separator,
        Key("Tam Ekrana Geç", "F11", 0x7A),
        new("Mission Control", () => _engine.OpenMissionControl(_monitor), "Win+Tab"),
        new("Görsel Zeka…", () => _engine.OpenVision(_monitor)),
        new("Launchpad", () => _engine.ToggleLaunchpad(_monitor), _engine.Settings.StartKey == Core.StartKey.Launchpad ? "Win" : ""),
        new("Masaüstünü Göster", () => Native.SendKeys(0x5B, 'D'), "Win+D"),
    ];

    private IEnumerable<MenuEntry> WindowMenu()
    {
        var h = Target;
        List<MenuEntry> list =
        [
            new("Küçült", () => _engine.MinimizeWindow(h), Enabled: HasWindow),
            new("Yakınlaştır", () => WindowTracker.ToggleZoom(h), Enabled: HasWindow),
            new("Doldur", () => Tiling.Apply(h, Tile.Fill), Enabled: HasWindow),
            new("Ortala", () => Tiling.Apply(h, Tile.Center), Enabled: HasWindow),
            MenuEntry.Separator,
            new("Sola Yerleştir", () => Tiling.Apply(h, Tile.Left), Enabled: HasWindow),
            new("Sağa Yerleştir", () => Tiling.Apply(h, Tile.Right), Enabled: HasWindow),
        ];
        var mine = _engine.ActiveAppWindows();
        if (mine.Count > 0) list.Add(MenuEntry.Separator);
        list.AddRange(mine.Take(12).Select(w => new MenuEntry(w.Title, () => WindowTracker.Activate(w.Hwnd), Checked: w.Hwnd == h)));
        return list;
    }

    private IEnumerable<MenuEntry> WifiMenu()
    {
        var s = _engine.Status;
        var list = new List<MenuEntry> { new(s.HasWifi ? "Wi-Fi" : "Ağ", Header: true) };
        if (s.HasWifi) list.Add(new(s.WifiOn ? "Wi-Fi'yi Kapat" : "Wi-Fi'yi Aç", () => _ = s.ToggleWifi()));
        if (s.NetworkName.Length > 0) list.Add(new(s.NetworkName, () => { }, Checked: true));
        else list.Add(new("Bağlı değil", Enabled: false));
        list.Add(MenuEntry.Separator);
        if (s.HasWifi) list.Add(new("Diğer Ağlar…", () => Power.Open("ms-availablenetworks:")));
        list.Add(new("Ağ Ayarları…", () => Power.Open("ms-settings:network-status")));
        return list;
    }

    private IEnumerable<MenuEntry> BluetoothMenu()
    {
        var s = _engine.Status;
        return
        [
            new("Bluetooth", Header: true),
            new(s.BluetoothOn ? "Bluetooth'u Kapat" : "Bluetooth'u Aç", () => _ = s.ToggleBluetooth()),
            MenuEntry.Separator,
            new("Bluetooth Ayarları…", () => Power.Open("ms-settings:bluetooth")),
        ];
    }

    private IEnumerable<MenuEntry> BatteryMenu()
    {
        var s = _engine.Status;
        return
        [
            new($"Pil: %{s.Battery}", Header: true),
            new("Güç Kaynağı: " + (s.Charging ? "Güç Adaptörü" : "Pil"), Enabled: false),
            MenuEntry.Separator,
            new("Pil Ayarları…", () => Power.Open("ms-settings:batterysaver")),
        ];
    }

    protected override IntPtr OnMessage(uint msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == TaskbarCreated) ExplorerRestarted?.Invoke();
        else if (msg == ShellHook) _engine.OnShellHook(w, l);
        else if (msg == AppBar.CallbackMessage && w == 1) AppBarMoved?.Invoke(); // ABN_POSCHANGED
        return IntPtr.Zero;
    }
}

internal static class FontExtensions
{
    /// <summary>Saat değişirken genişlik oynamasın diye eş genişlikli rakamlar.</summary>
    public static void FontFeature(this TextBlock t) => System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
}
