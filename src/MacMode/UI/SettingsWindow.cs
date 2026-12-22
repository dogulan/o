using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>macOS Sistem Ayarları görünümünde Mac Mode tercihleri. Değişiklikler anında uygulanır.</summary>
internal sealed class SettingsWindow : MacWindow
{
    private const double Wide = 760, Tall = 560, Side = 206;
    private readonly Engine _engine;
    private readonly MonitorInfo _monitor;
    private readonly ScrollViewer _page = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private readonly TextBlock _title;
    private readonly List<(Border Row, TextBlock Text, string Name, Func<UIElement> Build)> _tabs = [];
    private readonly DispatcherTimer _apply = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private int _current;

    private Settings S => _engine.Settings;

    public SettingsWindow(MonitorInfo m, Engine engine) : base(topmost: false)
    {
        (_engine, _monitor) = (engine, m);
        Title = "Mac Mode Ayarları";
        Theme.Refresh(S.Appearance);
        _title = Ui.Text("", 15, Theme.Text, FontWeights.Bold);
        _title.Margin = new Thickness(22, 17, 0, 10);
        _apply.Tick += (_, _) => { _apply.Stop(); _engine.ApplySettings(shell: true); };
        Closed += (_, _) => { if (_apply.IsEnabled) { _apply.Stop(); _engine.SaveSettings(); } };

        var side = new StackPanel { Margin = new Thickness(10, 50, 10, 10) };
        void Tab(string name, uint color, string glyph, Func<UIElement> build)
        {
            var text = Ui.Text(name, 13, Theme.Text, FontWeights.Medium);
            var icon = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), BorderBrush = Theme.B(0x59FFFFFF), BorderThickness = new Thickness(.8), Background = Theme.B(color), Margin = new Thickness(0, 0, 9, 0), Child = Glyph.Make(glyph, 14, Theme.White) };
            var row = new HitBorder { Height = 33, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 0, 8, 0), Background = Brushes.Transparent, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, text } } };
            System.Windows.Automation.AutomationProperties.SetName(row, name);
            var index = _tabs.Count;
            row.MouseLeftButtonDown += (_, e) => { e.Handled = true; Go(index); };
            _tabs.Add((row, text, name, build));
            side.Children.Add(row);
        }
        Tab("Genel", 0xFF8E8E93, "gear", General);
        Tab("Görünüm", 0xFF1C1C1E, "paint", LookPage);
        Tab("Menü Çubuğu", 0xFF0A7AFF, "menubar", BarPage);
        Tab("Siri ve Spotlight", 0xFF7D4DFF, "siri", SiriPage);
        Tab("Duvar Kağıdı", 0xFF32ADE6, "sun", WallpaperPage);
        Tab("Dock", 0xFF1C1C1E, "dock", DockPage);
        Tab("Ses ve İmleç", 0xFFFF2D55, "speaker", SoundPage);
        Tab("Pencere ve Oyun", 0xFF5856D6, "play", WindowsPage);
        Tab("Kısayollar", 0xFF636366, "keyboard", Shortcuts);
        Tab("Mac Mode", 0xFF0A7AFF, "check", AppPage);

        var content = new DockPanel { Children = { _title, _page } };
        DockPanel.SetDock(_title, Dock.Top);
        var sideBack = Sidebar(m, Side, side);
        content.Margin = new Thickness(Side, 0, 0, 8);
        Build(m, new Grid { Children = { sideBack, content } }, Wide, lights: true, height: Tall);
        Go(0);
    }

    public void Show(string page) { if (_tabs.FindIndex(t => t.Name == page) is var i and >= 0) Go(i); }

    private void Go(int i)
    {
        _current = i;
        for (var n = 0; n < _tabs.Count; n++)
        {
            _tabs[n].Row.Background = n == i ? Theme.Accent : Brushes.Transparent;
            _tabs[n].Text.Foreground = n == i ? Theme.White : Theme.Text;
        }
        _title.Text = _tabs[i].Name;
        _page.Content = _tabs[i].Build();
        _page.ScrollToTop();
    }

    private void Reload() => Go(_current);

    // ---- Yapı taşları ----

    private static StackPanel Page(params UIElement[] groups)
    {
        var p = new StackPanel { Margin = new Thickness(20, 4, 20, 16) };
        foreach (var g in groups) p.Children.Add(g);
        return p;
    }

    private static Border Group(params UIElement[] rows)
    {
        var p = new StackPanel();
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0) p.Children.Add(new Border { Height = 1, Background = Theme.Hairline, Margin = new Thickness(12, 0, 12, 0), Opacity = .6 });
            p.Children.Add(rows[i]);
        }
        return new Border { CornerRadius = new CornerRadius(14), Background = Theme.Card, BorderBrush = Theme.Hairline, BorderThickness = new Thickness(.8), Margin = new Thickness(0, 0, 0, 14), Child = p };
    }

    private static Grid Row(string title, string? detail, FrameworkElement? control)
    {
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(title, 13, Theme.Text) } };
        if (detail != null) texts.Children.Add(new TextBlock { Text = detail, FontSize = 11, Foreground = Theme.SubText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        var g = new Grid { Margin = new Thickness(12, 8, 12, 8), MinHeight = 24, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, Children = { texts } };
        if (control != null)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            control.Margin = new Thickness(14, 0, 0, 0);
            // Denetim, pencereyi sürüklemeye başlatmasın
            control.MouseLeftButtonDown += (_, e) => e.Handled = true;
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
        }
        return g;
    }

    private static Border Segments(string[] names, int selected, Action<int> changed)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        var parts = new List<Border>();
        void Paint() { for (var i = 0; i < parts.Count; i++) parts[i].Background = i == selected ? Theme.Dark ? Theme.B(0x59FFFFFF) : Theme.White : Brushes.Transparent; }
        for (var i = 0; i < names.Length; i++)
        {
            var n = i;
            var b = new HitBorder { CornerRadius = new CornerRadius(11), Padding = new Thickness(12, 3, 12, 4), Child = Ui.Text(names[i], 12, Theme.Text) };
            System.Windows.Automation.AutomationProperties.SetName(b, names[i]);
            Ui.OnClick(b, () => { if (selected == n) return; selected = n; Paint(); changed(n); });
            parts.Add(b);
            panel.Children.Add(b);
        }
        Paint();
        return new Border { CornerRadius = new CornerRadius(13), Padding = new Thickness(2), Background = Theme.Dark ? Theme.B(0x24FFFFFF) : Theme.B(0x14000000), Child = panel };
    }

    private MacSlider Slider(string glyph, double value, double min, double max, Action<double> set)
    {
        var s = new MacSlider(glyph, 20, accent: true) { Width = 190, Value = (value - min) / (max - min) };
        s.Changed += v => { set(min + v * (max - min)); _apply.Stop(); _apply.Start(); };
        return s;
    }

    private Border Switch(bool on, Action<bool> set, bool look = false, bool shell = false) => Ui.Toggle(on, v => { set(v); _engine.ApplySettings(look, shell); });

    // ---- Sayfalar ----

    private StackPanel General()
    {
        var list = new List<UIElement>
        {
            Group(
                Row("Açılış animasyonu", "Apple logosu ve ilerleme çubuğu", Switch(S.BootAnimation, v => S.BootAnimation = v)),
                Row("Açılış sesi", null, Switch(S.StartupChime, v => S.StartupChime = v)),
                Row("Oturum açılınca başlat", "Windows açıldığında doğrudan Mac Mode'a geç", Ui.Toggle(Installer.AutoStart, on => Log.Try("Otomatik başlatma", () => Installer.SetAutoStart(on))))),
        };
        var screens = Monitors.All().Count;
        var apply = Ui.Button("Şimdi Yeniden Aç", _engine.Relaunch, primary: true);
        var note = Group(Row("Yeni ekran düzeni", "Mac Mode kapanıp yeniden açılınca geçerli olur", apply));
        var group = Group(
            Row("Ekranlar", screens == 1 ? "Şu anda tek ekran bağlı" : $"{screens} ekran bağlı", Segments(["Tüm Ekranlar", "Yalnızca Ana Ekran"], (int)S.Monitors, i =>
            {
                S.Monitors = (MonitorMode)i;
                _engine.SaveSettings();
                note.Visibility = screens > 1 ? Visibility.Visible : Visibility.Collapsed;
            })));
        note.Visibility = Visibility.Collapsed;
        list.Add(group);
        list.Add(note);
        return Page([.. list]);
    }

    private StackPanel LookPage()
    {
        var preview = new Grid { Height = 150, Margin = new Thickness(0, 0, 0, 14) };
        void Preview()
        {
            Theme.Refresh(S.Appearance);
            var m = _monitor.Bounds;
            var area = new RECT(m.Left + m.Width / 8, m.Top + m.Height / 4, m.Right - m.Width / 8, m.Bottom - m.Height / 4);
            var path = _engine.WallpaperImage;
            var icons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 6, 8, 6) };
            foreach (var n in new[] { "finder", "launchpad", "siri", "photos", "music" }) icons.Children.Add(new Image { Source = IconService.Named(n), Width = 38, Height = 38, Margin = new Thickness(4, 0, 4, 0) });
            var dock = Pane(22, icons, Theme.DockTint, .6, lift: false);
            (dock.HorizontalAlignment, dock.VerticalAlignment, dock.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Bottom, new Thickness(0, 0, 0, 12));
            var text = new StackPanel { Margin = new Thickness(16, 9, 16, 10), Children = { Ui.Text("Liquid Glass", 13, Theme.Text, FontWeights.SemiBold), Ui.Text("Menüler ve paneller böyle görünür", 11.5, Theme.SubText) } };
            var card = Pane(18, text, Theme.PanelTint, .08, lift: true);
            (card.HorizontalAlignment, card.VerticalAlignment, card.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Top, new Thickness(0, 14, 0, 0));
            preview.Children.Clear();
            preview.Children.Add(new Border { CornerRadius = new CornerRadius(14), Background = Photo(path) ?? Glass.ForRegion(_monitor, area) });
            preview.Children.Add(card);
            preview.Children.Add(dock);
        }
        Preview();
        var slider = new MacSlider("paint", 22, accent: true) { Width = 230, Value = S.GlassTint };
        slider.Changed += v => { S.GlassTint = Math.Round(v, 2); Preview(); _apply.Stop(); _apply.Start(); };
        System.Windows.Automation.AutomationProperties.SetName(slider, "Liquid Glass");
        var ends = new Grid { Width = 230, Children = { Ui.Text("Şeffaf", 10.5, Theme.SubText), new TextBlock { Text = "Renkli", FontSize = 10.5, Foreground = Theme.SubText, HorizontalAlignment = HorizontalAlignment.Right } } };
        return Page(
            Group(Row("Görünüm", "Otomatik: Windows'un açık/koyu temasını izler", Segments(["Otomatik", "Açık", "Koyu"], (int)S.Appearance, i =>
            {
                S.Appearance = (Appearance)i;
                _engine.ApplySettings(shell: true);
                // Renkler pencere kurulurken okunur
                CloseNow();
                _engine.OpenSettings("Görünüm");
            }))),
            preview,
            Group(Row("Liquid Glass", "Camı ultra şeffaftan tamamen renkliye kadar ayarlayın", new StackPanel { Children = { slider, new Border { Height = 4 }, ends } })),
            Hint("Dock, menüler, Kontrol Merkezi, Spotlight ve Siri paneli bu ayarı kullanır."));
    }

    /// <param name="y">Önizlemedeki dikey yeri (0-1); camın arkasında duvar kağıdının o bölümü görünür.</param>
    private Grid Pane(double radius, UIElement child, Brush tint, double y, bool lift) => new()
    {
        Children =
        {
            new Border { CornerRadius = new CornerRadius(radius), Background = Glass.ForRegion(_monitor, Part(.28, .27 + .46 * y, .44, .16)) },
            new Border { CornerRadius = new CornerRadius(radius), Background = !lift ? null : Theme.Dark ? Theme.B(0x6B000000) : Theme.B(0x8CFFFFFF) },
            new Border { CornerRadius = new CornerRadius(radius), Background = tint, BorderBrush = Theme.Hairline, BorderThickness = new Thickness(.6) },
            new Border { CornerRadius = new CornerRadius(radius - .6), Margin = new Thickness(.6), BorderBrush = Theme.Specular, BorderThickness = new Thickness(1.1) },
            child,
        },
    };

    private RECT Part(double x, double y, double w, double h)
    {
        var b = _monitor.Bounds;
        return new RECT(b.Left + (int)(x * b.Width), b.Top + (int)(y * b.Height), b.Left + (int)((x + w) * b.Width), b.Top + (int)((y + h) * b.Height));
    }

    private string? _photoPath;
    private Brush? _photo;

    /// <summary>Önizlemenin arkasındaki keskin duvar kağıdı; bir kez okunur.</summary>
    private Brush? Photo(string? path)
    {
        if (path == null) return null;
        if (_photoPath == path) return _photo;
        (_photoPath, _photo) = (path, Load(path, 700) is { } i ? new ImageBrush(i) { Stretch = Stretch.UniformToFill } : null);
        return _photo;
    }

    private static BitmapImage? Load(string path, int width)
    {
        BitmapImage? img = null;
        Log.Try("Küçük resim", () =>
        {
            using var fs = File.OpenRead(path);
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = width;
            b.StreamSource = fs;
            b.EndInit();
            b.Freeze();
            img = b;
        });
        return img;
    }

    private StackPanel BarPage() => Page(
        Group(Row("Menü çubuğu arka planı", "Kapalıyken çubuk tümüyle saydamdır", Switch(S.MenuBarBackground, v => S.MenuBarBackground = v, shell: true))),
        Group(
            Row("Pil yüzdesi", "Pil simgesinin içinde gösterilir", Switch(S.BatteryPercent, v => S.BatteryPercent = v, shell: true)),
            Row("Ses", null, Switch(S.MenuSound, v => S.MenuSound = v, shell: true)),
            Row("Bluetooth", null, Switch(S.MenuBluetooth, v => S.MenuBluetooth = v, shell: true)),
            Row("Spotlight", null, Switch(S.MenuSpotlight, v => S.MenuSpotlight = v, shell: true))),
        Hint("Kapalı olanlara Kontrol Merkezi'nden ve klavyeden yine ulaşabilirsiniz."));

    private StackPanel SiriPage() => Page(
        Group(
            Row("Siri", "Menü çubuğundaki Siri simgesinden ya da Spotlight'tan açılır", Ui.Button("Siri'yi Aç", () => _engine.OpenSiriApp(_monitor))),
            Row("En iyi sonuç: Siri'ye Sor", "Spotlight'a soru ya da komut yazınca ilk sırada Siri gelir", Switch(S.SiriFirst, v => S.SiriFirst = v))),
        Group(
            Row("Görsel Zeka", "Ekranda bir alan seçin; metnini kopyalayın, çevirin ya da görselini arayın", Ui.Button("Alan Seç…", () => _engine.OpenVision(_monitor))),
            Row("Sohbet geçmişi", "Yalnızca bu bilgisayarda durur", Ui.Button("Tümünü Sil…", () => AlertWindow.Ask(_monitor, "Tüm Siri sohbetleri silinsin mi?", "Sabitlenenler de silinir. Bu işlemi geri alamazsınız.", "Tümünü Sil", _engine.ClearSiri)))),
        Hint("Apple'ın Siri AI modeli Windows'ta çalışmaz. Buradaki Siri komutları bilgisayarınızda anlayıp yapar; genel soruları siz seçerseniz Copilot'a ya da web'e gönderir. Dikte için Windows'un sesle yazması kullanılır."));

    private StackPanel WallpaperPage()
    {
        var wrap = new WrapPanel { Margin = new Thickness(8, 8, 8, 8) };
        void Thumb(string id, string name, string? path)
        {
            if (path == null) return;
            var img = Load(path, 280);
            var on = S.Wallpaper == id;
            var pic = new Border { Width = 136, Height = 85, CornerRadius = new CornerRadius(11), Background = img == null ? Theme.Card : new ImageBrush(img) { Stretch = Stretch.UniformToFill }, BorderBrush = on ? Theme.Accent : Theme.Hairline, BorderThickness = new Thickness(on ? 3 : .8) };
            var label = Ui.Text(name, 11.5, on ? Theme.Text : Theme.SubText);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.MaxWidth = 134;
            label.Margin = new Thickness(0, 4, 0, 0);
            var cell = new HitBorder { Margin = new Thickness(5), Background = Brushes.Transparent, Child = new StackPanel { Children = { pic, label } } };
            System.Windows.Automation.AutomationProperties.SetName(cell, name);
            cell.MouseLeftButtonDown += (_, e) => e.Handled = true;
            Ui.OnClick(cell, () => Choose(id));
            wrap.Children.Add(cell);
        }
        Thumb("AltinKapi", "Altın Kapı", Engine.WallpaperPath("AltinKapi"));
        Thumb("AltinKapiGece", "Altın Kapı Gece", Engine.WallpaperPath("AltinKapiGece"));
        Thumb("KopruGunBatimi", "Köprü Gün Batımı", Engine.WallpaperPath("KopruGunBatimi"));
        Thumb("KopruGece", "Köprü Gece", Engine.WallpaperPath("KopruGece"));
        Thumb("Alacakaranlik", "Alacakaranlık", Engine.WallpaperPath("Alacakaranlik"));
        Thumb("MaviDalga", "Mavi Dalga", Engine.WallpaperPath("MaviDalga"));
        Thumb("SabahGolu", "Sabah Gölü", Engine.WallpaperPath("SabahGolu"));
        if (Path.IsPathRooted(S.Wallpaper) && File.Exists(S.Wallpaper)) Thumb(S.Wallpaper, Path.GetFileNameWithoutExtension(S.Wallpaper), S.Wallpaper);
        return Page(
            Group(Row("Mac Mode duvar kağıdını kullan", "Kapalıyken kendi duvar kağıdınız kalır. Çıkışta her durumda özgün resim geri gelir.", Switch(S.ChangeWallpaper, v => S.ChangeWallpaper = v, look: true))),
            Group(wrap),
            Group(Row("Kendi resminiz", "JPG, PNG, BMP ya da HEIC", Ui.Button("Dosya Seç…", Pick))));
    }

    private void Choose(string id)
    {
        (S.Wallpaper, S.ChangeWallpaper) = (id, true);
        _engine.ApplySettings(look: true);
        Reload();
    }

    private void Pick()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = "Duvar kağıdı seçin", Filter = "Resimler|*.jpg;*.jpeg;*.png;*.bmp;*.heic;*.tif;*.tiff;*.webp" };
        if (d.ShowDialog(this) == true) Choose(d.FileName);
    }

    private StackPanel DockPage() => Page(
        Group(
            Row("Boyut", null, Slider("window", S.DockIconSize, 32, 96, v => S.DockIconSize = Math.Round(v))),
            Row("Büyütme", null, Slider("search", S.DockMagnification, 1, 2.5, v => S.DockMagnification = Math.Round(v, 2)))),
        Group(Row("Dock'u otomatik gizle", "Fare alt kenara gelince görünür", Switch(S.DockAutoHide, v => S.DockAutoHide = v, shell: true))),
        Group(Row("Dock'u sıfırla", "Sabitlenen uygulamalar ilk hâline döner", Ui.Button("Sıfırla", _engine.ResetDock))),
        Hint("Uygulama eklemek için .exe ya da kısayolu Dock'a sürükleyin. Çıkarmak için ikonu yukarı sürükleyip bırakın."));

    private static TextBlock Hint(string s) => new() { Text = s, FontSize = 11.5, Foreground = Theme.SubText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 10) };

    private StackPanel SoundPage() => Page(
        Group(
            Row("Sistem sesleri", "Bildirim, uyarı ve çöp sepeti sesleri", Switch(S.SystemSounds, v => S.SystemSounds = v, look: true)),
            Row("Ses düzeyi değişince ses çal", null, Switch(S.VolumePop, v => { S.VolumePop = v; if (v) SoundController.Play("pop"); }))),
        Group(
            Row("macOS imleçleri", null, Switch(S.ChangeCursors, v => S.ChangeCursors = v, look: true)),
            Row("İmleç rengi", null, Segments(["Beyaz", "Siyah"], S.BlackCursor ? 1 : 0, i => { S.BlackCursor = i == 1; _engine.ApplySettings(look: true); }))),
        Hint(@"Kendi seslerinizi kullanmak için chime.wav, pop.wav, trash.wav, notification.wav ya da alert.wav dosyalarını Mac Mode veri klasöründeki Sounds klasörüne koyun."),
        OpenFolder());

    private StackPanel WindowsPage() => Page(
        Group(
            Row("Mac pencere düğmeleri", "Windows'un küçült, büyüt ve kapat düğmelerinin yerine kırmızı, sarı ve yeşil düğmeler", Switch(S.TrafficLights, v => S.TrafficLights = v)),
            Row("Küçültme efekti", null, Segments(["Cin", "Ölçek", "Windows"], (int)S.MinimizeEffect, i => { S.MinimizeEffect = (MinimizeEffect)i; _engine.SaveSettings(); }))),
        Group(
            Row("Win tuşu", "Başlat menüsünün yerine ne açılsın", Segments(["Launchpad", "Spotlight", "Windows"], (int)S.StartKey, i => { S.StartKey = (StartKey)i; _engine.ApplySettings(); })),
            Row("Alt+Tab", "Mac uygulama değiştiricisi", Switch(S.AppSwitcher, v => S.AppSwitcher = v)),
            Row("Win+Tab", "Mission Control", Switch(S.MissionControl, v => S.MissionControl = v)),
            Row("Ses tuşları", "Windows göstergesinin yerine Mac ses göstergesi", Switch(S.VolumeHud, v => S.VolumeHud = v))),
        Group(Row("Oyun kipi", "Tam ekran oyun ya da video açılınca Dock ve menü çubuğu gizlenir", Switch(S.GameMode, v => S.GameMode = v))),
        Hint("Köşe yuvarlama ve pencere gölgelerini Windows 11 kendisi çizer; Mac Mode bu ayarlara dokunmaz."));

    private StackPanel Shortcuts()
    {
        Grid Key(string what, string keys) => Row(what, null, new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 3, 8, 4), Background = Theme.Dark ? Theme.B(0x24FFFFFF) : Theme.B(0x14000000), Child = Ui.Text(keys, 12, Theme.Text, FontWeights.Medium) });
        return Page(
            Group(Key("Windows Moduna Dön", "Ctrl+Shift+Alt+W"), Key("Spotlight", _engine.SpotlightHotkey ?? "Kullanılamıyor"), Key("Launchpad", S.StartKey == StartKey.Launchpad ? "Win" : "Dock'tan"),
                Key("Mission Control", S.MissionControl ? "Win+Tab" : "Görünüm menüsünden"), Key("Uygulama değiştir", "Alt+Tab"), Key("Uygulamanın pencereleri arasında geç", "Alt + Tab'ın üstündeki tuş")),
            Group(Key("Sonucun klasörünü aç (Spotlight)", "Ctrl+Enter"), Key("Launchpad'de sayfa değiştir", "Fare tekeri / Page Up-Down"), Key("Menüler arasında gezin", "← →")),
            Hint(_engine.SpotlightHotkey == "Alt+Space" ? "" : "Alt+Space başka bir uygulama tarafından kullanılıyor (ör. PowerToys Run)."));
    }

    private Border OpenFolder() => Group(Row("Veri klasörü", "Özel ikonlar: Icons\\uygulama-adı.png", Ui.Button("Klasörü Aç", () =>
    {
        foreach (var d in new[] { AppPaths.CustomIcons, Path.Combine(AppPaths.Data, "Sounds") }) Directory.CreateDirectory(d);
        Power.Open(AppPaths.Data);
    })));

    private StackPanel AppPage() => Page(
        Group(
            Row("Sürüm", null, Ui.Text(typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3) ?? "", 13, Theme.SubText)),
            Row("Windows Moduna Dön", "Görev çubuğu, duvar kağıdı, imleç ve sesler geri gelir", Ui.Button("Geri Dön", () => _engine.RequestExit("Ayarlar"), primary: true))),
        OpenFolder(),
        Group(Row("Mac Mode'u kaldır", "Kısayollar, ayarlar ve program dosyaları silinir", Ui.Button("Kaldır…", () =>
            AlertWindow.Ask(_monitor, "Mac Mode kaldırılsın mı?", "Önce Windows eski hâline getirilir, sonra Mac Mode'un tüm dosyaları silinir.", "Kaldır", () =>
                Process.Start(new ProcessStartInfo(AppPaths.Exe, "--uninstall") { UseShellExecute = false })?.Dispose())))));
}
