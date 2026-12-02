using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GlassShell.Core;
using GlassShell.Interop;

namespace GlassShell.UI;

/// <summary>
/// Kontrol Merkezi: tüm modüllerin aç/kapat anahtarları, tema, performans ve acil çıkış.
/// Sadece açıkken bellekte durur; kapatılınca tamamen serbest bırakılır.
/// </summary>
public sealed class SettingsWindow : Window
{
    private readonly SettingsService _settings;
    private readonly ContentControl _page = new();
    private readonly DispatcherTimer _perfTimer;
    private TextBlock? _perfText;
    private TextBlock? _statusText;
    private TimeSpan _lastCpu;
    private DateTime _lastCpuAt;
    private string _currentPage = "general";

    public SettingsWindow(SettingsService settings)
    {
        _settings = settings;
        Title = "GlassShell — Ayarlar";
        Width = 880;
        Height = 620;
        MinWidth = 720;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Ui.TextFont;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "Window.Bg");
        SetResourceReference(ForegroundProperty, "Glass.Fg");

        _perfTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _perfTimer.Tick += (_, _) => UpdatePerf();

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // ------------------------------------------------------------ kenar menü
        var side = new Border { Padding = new Thickness(14, 18, 14, 14) };
        side.SetResourceReference(Border.BackgroundProperty, "Window.Sidebar");
        var sideStack = new DockPanel();
        side.Child = sideStack;

        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 22) };
        DockPanel.SetDock(brand, Dock.Top);
        var logo = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(9) };
        logo.SetResourceReference(Border.BackgroundProperty, "Glass.Accent");
        logo.Child = Ui.Icon(Glyph.Notch, 14, "Glass.OnAccent");
        brand.Children.Add(logo);
        var brandText = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        brandText.Children.Add(Ui.Text("GlassShell", 15, FontWeights.SemiBold));
        brandText.Children.Add(Ui.Text($"Sürüm {AppVersion}", 11, null, "Glass.FgFaint"));
        brand.Children.Add(brandText);
        sideStack.Children.Add(brand);

        _statusText = Ui.Text("", 11.5, null, "Glass.FgDim");
        _statusText.TextWrapping = TextWrapping.Wrap;
        _statusText.Margin = new Thickness(8, 10, 0, 0);
        DockPanel.SetDock(_statusText, Dock.Bottom);
        sideStack.Children.Add(_statusText);

        var nav = new StackPanel();
        nav.Children.Add(Nav("general", Glyph.Home, "Genel", true));
        nav.Children.Add(Nav("look", Glyph.Color, "Görünüm ve Tema"));
        nav.Children.Add(Nav("notch", Glyph.Notch, "Dinamik Çentik"));
        nav.Children.Add(Nav("dock", Glyph.Dock, "Yüzen Dock"));
        nav.Children.Add(Nav("widgets", Glyph.Widget, "Masaüstü Widget'ları"));
        nav.Children.Add(Nav("perf", Glyph.Game, "Performans"));
        nav.Children.Add(Nav("about", Glyph.Info, "Hakkında"));
        sideStack.Children.Add(nav);
        root.Children.Add(side);

        // ------------------------------------------------------------ içerik
        var scroll = new ScrollViewer
        {
            Content = _page,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(30, 24, 30, 24),
            Focusable = false,
        };
        Grid.SetColumn(scroll, 1);
        root.Children.Add(scroll);

        Content = root;
        ShowPage("general");
        UpdateStatus();

        App.Instance.Guard.SuspendChanged += OnSuspendChanged;
        SourceInitialized += (_, _) => ApplyTitleBarTheme();
        ThemeManager.ThemeChanged += OnThemeChanged;
        Closed += (_, _) =>
        {
            _perfTimer.Stop();
            App.Instance.Guard.SuspendChanged -= OnSuspendChanged;
            ThemeManager.ThemeChanged -= OnThemeChanged;
        };
    }

    private static string AppVersion => Program.Version;

    private void OnSuspendChanged(bool _) => UpdateStatus();
    private void OnThemeChanged(ThemeSettings _) => ApplyTitleBarTheme();

    private void ApplyTitleBarTheme()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == IntPtr.Zero) return;
        Native.SetDwm(h, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ThemeManager.IsLight(_settings.Current.Theme) ? 0 : 1);
    }

    private void UpdateStatus()
    {
        if (_statusText is null) return;
        var g = App.Instance.Guard;
        _statusText.Text = g.ManualPause ? "● Duraklatıldı (tepsiden)"
                         : g.IsSuspended ? "● Uykuda — tam ekran uygulama algılandı"
                         : "● Aktif";
    }

    private RadioButton Nav(string id, string glyph, string text, bool selected = false)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Ui.Icon(glyph, 14, "Glass.FgDim");
        icon.Width = 20;
        icon.Margin = new Thickness(0, 0, 12, 0);
        sp.Children.Add(icon);
        var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(t);
        var rb = new RadioButton { Content = sp, GroupName = "nav", Style = Ui.Style("NavButton"), IsChecked = selected };
        rb.Checked += (_, _) => ShowPage(id);
        return rb;
    }

    // ================================================================ sayfalar
    private void ShowPage(string id)
    {
        _currentPage = id;
        _perfTimer.Stop();
        _perfText = null;
        _page.Content = id switch
        {
            "look" => LookPage(),
            "notch" => NotchPage(),
            "dock" => DockPage(),
            "widgets" => ComingSoon("Masaüstü Widget'ları", "Faz 3",
                "Masaüstü katmanına sabitlenen cam kartlar: CPU / GPU / sıcaklık / RAM / ağ hızı monitörü, " +
                "minimalist takvim ve hızlı başlatıcı. Masaüstü görünmüyorken veri okumayı tamamen durdurur."),
            "perf" => PerfPage(),
            "about" => AboutPage(),
            _ => GeneralPage(),
        };
    }

    private StackPanel Page(string title, string? subtitle = null)
    {
        var sp = new StackPanel { MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
        var t = Ui.Text(title, 26, FontWeights.SemiBold);
        t.FontFamily = Ui.DisplayFont;
        sp.Children.Add(t);
        if (subtitle is not null)
        {
            var s = Ui.Text(subtitle, 13, null, "Glass.FgDim");
            s.TextWrapping = TextWrapping.Wrap;
            s.Margin = new Thickness(0, 4, 0, 0);
            sp.Children.Add(s);
        }
        sp.Children.Add(new Border { Height = 18 });
        return sp;
    }

    private static Border Card(params UIElement[] children)
    {
        var sp = new StackPanel();
        for (int i = 0; i < children.Length; i++)
        {
            if (i > 0)
            {
                var sep = new Border { Height = 1, Margin = new Thickness(0, 12, 0, 12) };
                sep.SetResourceReference(Border.BackgroundProperty, "Glass.Stroke");
                sp.Children.Add(sep);
            }
            sp.Children.Add(children[i]);
        }
        var b = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(18, 16, 18, 16),
            Margin = new Thickness(0, 0, 0, 12),
            BorderThickness = new Thickness(1),
            Child = sp,
        };
        b.SetResourceReference(Border.BackgroundProperty, "Window.Card");
        b.SetResourceReference(Border.BorderBrushProperty, "Glass.Stroke");
        return b;
    }

    private static TextBlock Section(string text)
    {
        var t = Ui.Text(text, 13, FontWeights.SemiBold, "Glass.FgDim");
        t.Margin = new Thickness(2, 10, 0, 8);
        return t;
    }

    /// <summary>Başlık + açıklama solda, kontrol sağda.</summary>
    private static Grid Row(string title, string? desc, UIElement control)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 20, 0) };
        left.Children.Add(Ui.Text(title, 13.5));
        if (desc is not null)
        {
            var d = Ui.Text(desc, 12, null, "Glass.FgDim");
            d.TextWrapping = TextWrapping.Wrap;
            d.Margin = new Thickness(0, 2, 0, 0);
            left.Children.Add(d);
        }
        g.Children.Add(left);
        if (control is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        g.Children.Add(control);
        return g;
    }

    /// <summary>Çerçeveli segmentli seçim kutusu (içine SegButton stilli RadioButton'lar eklenir).</summary>
    private static (Border box, Panel panel) Segmented(bool wrap = false)
    {
        var box = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left };
        box.SetResourceReference(Border.BackgroundProperty, "Glass.Hover");
        box.SetResourceReference(Border.BorderBrushProperty, "Glass.Stroke");
        Panel panel = wrap ? new WrapPanel() : new StackPanel { Orientation = Orientation.Horizontal };
        box.Child = panel;
        return (box, panel);
    }

    private static CheckBox Switch(bool value, Action<bool> onChange)
    {
        var cb = Ui.Toggle("", value, onChange);
        return cb;
    }

    /// <summary>Kaydırıcı + sağında değer etiketi.</summary>
    private static FrameworkElement ValueSlider(double min, double max, double value, Func<double, string> format, Action<double> onChange, double width = 220)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var label = Ui.Text(format(value), 12.5, FontWeights.SemiBold, "Glass.FgDim");
        label.Width = 64;
        label.TextAlignment = TextAlignment.Right;
        label.Margin = new Thickness(0, 0, 12, 0);
        var s = Ui.Slider(min, max, value);
        s.Width = width;
        s.ValueChanged += (_, e) => { label.Text = format(e.NewValue); onChange(e.NewValue); };
        sp.Children.Add(label);
        sp.Children.Add(s);
        return sp;
    }

    // ---------------------------------------------------------------- Genel
    private UIElement GeneralPage()
    {
        var s = _settings.Current;
        var p = Page("Genel", "GlassShell'in nasıl başlayacağını ve tam ekran uygulamalarda nasıl davranacağını seçin.");

        p.Children.Add(Card(
            Row("Windows ile başlat", "Oturum açtığınızda GlassShell otomatik olarak başlasın.",
                Switch(s.General.AutoStart, v => _settings.Update(x => x.General.AutoStart = v))),
            Row("Otomatik oyun modu", "Tam ekran bir oyun, video veya uygulama açıldığında tüm modüller anında uyur: pencereler gizlenir, zamanlayıcılar ve sensörler durur.",
                Switch(s.General.GameModeEnabled, v => _settings.Update(x => x.General.GameModeEnabled = v))),
            Row("Tam ekran kontrol aralığı", "Ön plan penceresi değişimi zaten anında algılanır; bu, yerinde tam ekrana geçişler (F11) içindir.",
                ValueSlider(500, 5000, s.General.GameModePollMs, v => $"{v / 1000:0.0} sn",
                    v => _settings.Update(x => x.General.GameModePollMs = (int)(Math.Round(v / 250) * 250)), 180))
        ));

        p.Children.Add(Section("Kısayollar"));
        var deskBtn = Ui.PillButton("Masaüstüne kısayol oluştur", CreateDesktopShortcut);
        var folderBtn = Ui.PillButton("Ayar klasörünü aç", () => Launch(SettingsService.Folder));
        var row = new WrapPanel();
        deskBtn.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(deskBtn);
        row.Children.Add(folderBtn);
        p.Children.Add(Card(
            Row("Çentiği aç / kapat", "Fareyi götürmeden çentiği açmak için.", HotkeyLabel(s.Notch.Hotkey)),
            Row("Acil çıkış", "Her şeyi kapatır ve Windows'u orijinal hâline döndürür.", HotkeyLabel(s.General.PanicHotkey)),
            row
        ));

        p.Children.Add(Section("Sıfırlama"));
        var reset = Ui.PillButton("Varsayılan ayarlara dön", () =>
        {
            if (MessageBox.Show(this, "Tüm ayarlar varsayılan değerlere dönsün mü?", "GlassShell",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                _settings.ResetToDefaults();
                ShowPage(_currentPage);
            }
        });
        var panic = Ui.PillButton("Acil Çıkış — her şeyi kapat", () => App.Instance.EmergencyExit(), "DangerButton");
        reset.Margin = new Thickness(0, 0, 8, 0);
        var resetRow = new WrapPanel();
        resetRow.Children.Add(reset);
        resetRow.Children.Add(panic);
        p.Children.Add(Card(resetRow));
        return p;
    }

    private static Border HotkeyLabel(string text)
    {
        var b = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 4, 10, 4), BorderThickness = new Thickness(1) };
        b.SetResourceReference(Border.BackgroundProperty, "Glass.Hover");
        b.SetResourceReference(Border.BorderBrushProperty, "Glass.Stroke");
        var t = Ui.Text(text, 12, FontWeights.SemiBold);
        t.FontFamily = new FontFamily("Cascadia Mono, Consolas");
        b.Child = t;
        return b;
    }

    // ---------------------------------------------------------------- Görünüm
    private UIElement LookPage()
    {
        var t = _settings.Current.Theme;
        var p = Page("Görünüm ve Tema", "Hazır temalardan birini seçin veya cam efektini ve vurgu rengini kendiniz ayarlayın.");

        // Hazır temalar
        p.Children.Add(Section("Hazır temalar"));
        var presets = new WrapPanel();
        foreach (var preset in ThemeManager.Presets)
        {
            var pr = preset;
            var rb = new RadioButton { GroupName = "preset", Style = Ui.Style("PresetCard"), IsChecked = t.Preset == pr.Name, Content = PresetPreview(pr) };
            rb.Checked += (_, _) =>
            {
                _settings.Update(x => ThemeManager.ApplyPreset(x.Theme, pr));
                ShowPage("look"); // kaydırıcıları yeni değerlerle yenile
            };
            presets.Children.Add(rb);
        }
        p.Children.Add(presets);

        // Bulanıklık modu
        p.Children.Add(Section("Cam efekti"));
        var (seg, segPanel) = Segmented();
        foreach (var (mode, label) in new[] { (BackdropMode.Acrylic, "Acrylic"), (BackdropMode.Blur, "Bulanık"), (BackdropMode.Solid, "Ultra Performans") })
        {
            var m = mode;
            var rb = new RadioButton { Content = label, GroupName = "backdrop", Style = Ui.Style("SegButton"), IsChecked = t.Backdrop == m };
            rb.Checked += (_, _) => _settings.Update(x => x.Theme.Backdrop = m);
            segPanel.Children.Add(rb);
        }

        p.Children.Add(Card(
            Row("Bulanıklık türü", "Acrylic: Windows 11'in yerel buzlu camı. Bulanık: daha sade. Bu iki modda köşeleri Windows 11 yuvarlatır. Ultra Performans: bulanıklık kapalı, düz yarı saydam renk, tam hap şekli ve en düşük GPU yükü.", seg),
            Row("Cam yoğunluğu", "Düşük değer daha saydam, yüksek değer daha koyu/okunaklı bir cam verir.",
                ValueSlider(0, 100, t.TintOpacity * 100, v => $"%{v:0}", v => _settings.Update(x => x.Theme.TintOpacity = Math.Round(v) / 100.0)))
        ));

        // Vurgu rengi
        p.Children.Add(Section("Vurgu rengi"));
        var swatches = new WrapPanel();
        foreach (var hex in ThemeManager.AccentSwatches)
        {
            var h = hex;
            var rb = new RadioButton { GroupName = "accent", Style = Ui.Style("SwatchButton"), Background = Ui.Brush(h), ToolTip = h,
                IsChecked = string.Equals(t.Accent, h, StringComparison.OrdinalIgnoreCase) };
            rb.Checked += (_, _) => _settings.Update(x => x.Theme.Accent = h);
            swatches.Children.Add(rb);
        }
        p.Children.Add(Card(swatches));

        var note = Ui.Text("İpucu: Kendi temanızı eklemek için Core/ThemeManager.cs içindeki Presets listesine bir satır eklemeniz yeterli. " +
                           "Ayarlar ayrıca %AppData%\\GlassShell\\settings.json dosyasında elle düzenlenebilir.", 12, null, "Glass.FgFaint");
        note.TextWrapping = TextWrapping.Wrap;
        note.Margin = new Thickness(2, 4, 0, 0);
        p.Children.Add(note);
        return p;
    }

    private static UIElement PresetPreview(ThemePreset pr)
    {
        var tint = ThemeManager.Parse(pr.Tint, Colors.Black);
        var fg = ThemeManager.Parse(pr.Foreground, Colors.White);
        var g = new Grid { Width = 118, Height = 76 };
        var bg = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = new LinearGradientBrush(
                ThemeManager.WithAlpha(tint, 1),
                ThemeManager.WithAlpha(Color.FromRgb((byte)Math.Min(255, tint.R + 30), (byte)Math.Min(255, tint.G + 30), (byte)Math.Min(255, tint.B + 40)), 1),
                45),
        };
        g.Children.Add(bg);
        // mini çentik
        var notch = new Border { Width = 46, Height = 10, CornerRadius = new CornerRadius(0, 0, 5, 5), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Background = new SolidColorBrush(ThemeManager.WithAlpha(fg, 0.18)) };
        g.Children.Add(notch);
        // mini dock
        var dock = new Border { Width = 70, Height = 12, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8), Background = new SolidColorBrush(ThemeManager.WithAlpha(fg, 0.18)) };
        var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(ThemeManager.Parse(pr.Accent, Colors.White)) };
        dock.Child = dot;
        g.Children.Add(dock);
        var name = new TextBlock { Text = pr.Name, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(fg), Margin = new Thickness(8, 16, 0, 0), FontFamily = Ui.TextFont };
        g.Children.Add(name);
        return g;
    }

    // ---------------------------------------------------------------- Çentik
    private UIElement NotchPage()
    {
        var n = _settings.Current.Notch;
        var p = Page("Dinamik Çentik", "Ekranın üst ortasındaki çentik. Üzerine gelince genişler: müzik, pano, ses çıkışı ve ayarlar.");

        p.Children.Add(Card(
            Row("Çentiği göster", null, Switch(n.Enabled, v => _settings.Update(x => x.Notch.Enabled = v))),
            Row("Şarkı değişince kısa süre göster", "Yeni parça başladığında çentik birkaç saniyeliğine genişleyip şarkı adını gösterir.",
                Switch(n.PeekOnTrackChange, v => _settings.Update(x => x.Notch.PeekOnTrackChange = v)))
        ));

        p.Children.Add(Section("Hangi ekranda?"));
        var (monitors, monitorPanel) = Segmented(wrap: true);
        foreach (var m in Monitors.GetAll())
        {
            var idx = m.Index;
            var rb = new RadioButton { Content = m.ToString(), GroupName = "notchmon", Style = Ui.Style("SegButton"), IsChecked = n.MonitorIndex == idx };
            rb.Checked += (_, _) => _settings.Update(x => x.Notch.MonitorIndex = idx);
            monitorPanel.Children.Add(rb);
        }
        p.Children.Add(Card(monitors));

        p.Children.Add(Section("Boyut ve zamanlama"));
        p.Children.Add(Card(
            Row("Kapalı genişlik", null, ValueSlider(140, 320, n.CollapsedWidth, v => $"{v:0} px", v => _settings.Update(x => x.Notch.CollapsedWidth = Math.Round(v)))),
            Row("Kapalı yükseklik", null, ValueSlider(24, 44, n.CollapsedHeight, v => $"{v:0} px", v => _settings.Update(x => x.Notch.CollapsedHeight = Math.Round(v)))),
            Row("Açık genişlik", null, ValueSlider(420, 640, n.ExpandedWidth, v => $"{v:0} px", v => _settings.Update(x => x.Notch.ExpandedWidth = Math.Round(v)))),
            Row("Açık yükseklik", null, ValueSlider(200, 300, n.ExpandedHeight, v => $"{v:0} px", v => _settings.Update(x => x.Notch.ExpandedHeight = Math.Round(v)))),
            Row("Açılma gecikmesi", "Fare çentiğin üzerinde bu kadar bekleyince açılır (yanlışlıkla açılmayı önler).",
                ValueSlider(0, 600, n.HoverDelayMs, v => $"{v:0} ms", v => _settings.Update(x => x.Notch.HoverDelayMs = (int)v))),
            Row("Kapanma gecikmesi", null,
                ValueSlider(100, 1500, n.CollapseDelayMs, v => $"{v:0} ms", v => _settings.Update(x => x.Notch.CollapseDelayMs = (int)v)))
        ));
        return p;
    }

    // ---------------------------------------------------------------- Dock
    private UIElement DockPage()
    {
        var d = _settings.Current.Dock;
        var p = Page("Yüzen Dock", "Ekranın altında yüzen hap şeklinde görev çubuğu. Uygulama simgesine sağ tıklayarak Dock'a sabitleyebilir veya kaldırabilirsiniz.");

        p.Children.Add(Card(
            Row("Dock'u göster", null, Switch(d.Enabled, v => _settings.Update(x => x.Dock.Enabled = v))),
            Row("Üzerine gelince büyüt", null, Switch(d.Magnify, v => _settings.Update(x => x.Dock.Magnify = v)))
        ));

        p.Children.Add(Section("Windows görev çubuğu"));
        var (tb, tbPanel) = Segmented();
        foreach (var (mode, label) in new[] { (TaskbarMode.Hidden, "Dock görev çubuğunun yerini alsın"), (TaskbarMode.Untouched, "Windows görev çubuğu kalsın") })
        {
            var m = mode;
            var rb = new RadioButton { Content = label, GroupName = "taskbar", Style = Ui.Style("SegButton"), IsChecked = d.TaskbarMode == m };
            rb.Checked += (_, _) => _settings.Update(x => x.Dock.TaskbarMode = m);
            tbPanel.Children.Add(rb);
        }
        var tbNote = Ui.Text("Windows görev çubuğu gizlenir ve Dock tam onun yerine oturur. Windows'un ekran düzeni değişmez: " +
                             "masaüstü simgeleri yerinde kalır, pencereler eskisi gibi aynı yerde biter, fare aşağı inince eski çubuk açılmaz. " +
                             "Başlat, arama, görev görünümü, tepsi, bildirimler ve masaüstünü göster Dock'tan çalışır. " +
                             "GlassShell kapanınca, Acil Çıkış'ta (Ctrl+Alt+Shift+End) veya bir çökmeden sonraki ilk açılışta görev çubuğu geri gelir.", 12, null, "Glass.FgDim");
        tbNote.TextWrapping = TextWrapping.Wrap;
        p.Children.Add(Card(tb, tbNote));

        p.Children.Add(Section("İçerik"));
        p.Children.Add(Card(
            Row("Mini medya kontrolü", "Çalan parçanın kapağı ve oynat/duraklat. Kapağa tıklamak çentiği açar.",
                Switch(d.ShowMedia, v => _settings.Update(x => x.Dock.ShowMedia = v))),
            Row("Sistem tepsisi özeti", "Gizli simgeler, ağ, ses (tekerlekle ayarlanır) ve pil.",
                Switch(d.ShowTray, v => _settings.Update(x => x.Dock.ShowTray = v))),
            Row("Saat ve tarih", "Tıklayınca bildirim merkezi ve takvim açılır.",
                Switch(d.ShowClock, v => _settings.Update(x => x.Dock.ShowClock = v)))
        ));

        p.Children.Add(Section("Hangi ekranda?"));
        var (monitors, monitorPanel) = Segmented(wrap: true);
        foreach (var m in Monitors.GetAll())
        {
            var idx = m.Index;
            var rb = new RadioButton { Content = m.ToString(), GroupName = "dockmon", Style = Ui.Style("SegButton"), IsChecked = d.MonitorIndex == idx };
            rb.Checked += (_, _) => _settings.Update(x => x.Dock.MonitorIndex = idx);
            monitorPanel.Children.Add(rb);
        }
        p.Children.Add(Card(monitors));

        p.Children.Add(Section("Boyut"));
        p.Children.Add(Card(
            Row("Yükseklik", "Görev çubuğunun yerindeyken Dock o şeride sığacak kadar küçülür.", ValueSlider(36, 72, d.Height, v => $"{v:0} px", v => _settings.Update(x => x.Dock.Height = Math.Round(v)))),
            Row("Simge boyutu", null, ValueSlider(24, 44, d.IconSize, v => $"{v:0} px", v => _settings.Update(x => x.Dock.IconSize = Math.Round(v)))),
            Row("Alttan boşluk", "Yalnızca Windows görev çubuğu kaldığında (Dock yüzerken).", ValueSlider(0, 30, d.BottomMargin, v => $"{v:0} px", v => _settings.Update(x => x.Dock.BottomMargin = Math.Round(v))))
        ));

        p.Children.Add(Section("Sabitlenmiş uygulamalar"));
        var import = Ui.PillButton("Windows görev çubuğundan yeniden içe aktar", () =>
        {
            var list = Modules.FloatingDock.DockModule.ImportTaskbarPins();
            _settings.Update(x => x.Dock.Pinned = list);
        });
        var pinNote = Ui.Text($"Şu an {d.Pinned?.Count ?? 0} uygulama sabitli. Dock'taki bir simgeye sağ tıklayarak sabitleyin veya kaldırın.", 12, null, "Glass.FgDim");
        pinNote.TextWrapping = TextWrapping.Wrap;
        p.Children.Add(Card(pinNote, import));
        return p;
    }

    private UIElement ComingSoon(string title, string phase, string description)
    {
        var p = Page(title);
        var badge = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
        badge.SetResourceReference(Border.BackgroundProperty, "Glass.AccentSoft");
        badge.Child = Ui.Text($"{phase}'de geliyor", 12, FontWeights.SemiBold, "Glass.Accent");
        var d = Ui.Text(description, 13, null, "Glass.FgDim");
        d.TextWrapping = TextWrapping.Wrap;
        var sp = new StackPanel();
        sp.Children.Add(badge);
        sp.Children.Add(d);
        p.Children.Add(Card(sp));
        return p;
    }

    // ---------------------------------------------------------------- Performans
    private UIElement PerfPage()
    {
        var p = Page("Performans", "Hedef: boşta %0,5'in altında CPU ve 40–60 MB RAM. Değerler bu pencere açıkken 2 saniyede bir ölçülür.");
        _perfText = Ui.Text("Ölçülüyor…", 13.5);
        _perfText.TextWrapping = TextWrapping.Wrap;
        _perfText.FontFamily = new FontFamily("Cascadia Mono, Consolas");
        var trim = Ui.PillButton("Belleği şimdi boşalt", () => { MemoryTrimmer.Trim(); UpdatePerf(); });
        var pause = Ui.Toggle("Tüm modülleri elle duraklat", App.Instance.Guard.ManualPause, v => App.Instance.Guard.ManualPause = v);
        p.Children.Add(Card(_perfText, trim));
        p.Children.Add(Card(pause));

        var note = Ui.Text("Not: Ayarlar penceresinin kendisi de birkaç MB kullanır; gerçek boşta tüketimi görmek için bu pencereyi kapatıp " +
                           "Görev Yöneticisi'ne bakın. Görev Yöneticisi'ndeki \"Bellek\" sütunu özel çalışma kümesini gösterir.", 12, null, "Glass.FgFaint");
        note.TextWrapping = TextWrapping.Wrap;
        p.Children.Add(note);

        var proc = Process.GetCurrentProcess();
        _lastCpu = proc.TotalProcessorTime;
        _lastCpuAt = DateTime.UtcNow;
        _perfTimer.Start();
        UpdatePerf();
        return p;
    }

    private void UpdatePerf()
    {
        if (_perfText is null) return;
        var proc = Process.GetCurrentProcess();
        var now = DateTime.UtcNow;
        var cpu = proc.TotalProcessorTime;
        double elapsed = (now - _lastCpuAt).TotalMilliseconds;
        double cpuPct = elapsed > 0 ? (cpu - _lastCpu).TotalMilliseconds / (elapsed * Environment.ProcessorCount) * 100 : 0;
        _lastCpu = cpu;
        _lastCpuAt = now;
        long pws = MemoryInfo.PrivateWorkingSet();

        _perfText.Text =
            $"CPU (son 2 sn)     : %{cpuPct:0.00}\n" +
            $"Görev Yöneticisi   : {(pws >= 0 ? $"{pws / 1048576.0:0.0} MB" : "-")}  (özel çalışma kümesi)\n" +
            $"Çalışma kümesi     : {proc.WorkingSet64 / 1048576.0:0.0} MB  (paylaşılan DLL'ler dahil)\n" +
            $"Ayrılan (commit)   : {proc.PrivateMemorySize64 / 1048576.0:0.0} MB\n" +
            $"Yönetilen yığın    : {GC.GetTotalMemory(false) / 1048576.0:0.0} MB\n" +
            $"Thread sayısı      : {proc.Threads.Count}\n" +
            $"Durum              : {(App.Instance.Guard.IsSuspended ? "Uykuda" : "Aktif")}";
    }

    // ---------------------------------------------------------------- Hakkında
    private UIElement AboutPage()
    {
        var p = Page("Hakkında");
        var d = Ui.Text(
            "GlassShell — Windows 11 için ultra hafif, açık kaynaklı cam arayüz paketi.\n\n" +
            "• C# / .NET 8 + WPF, Electron veya tarayıcı motoru yok.\n" +
            "• Bulanıklık Windows'un kendi kompozitörü (DWM) tarafından GPU'da yapılır.\n" +
            "• Medya bilgisi Windows SMTC üzerinden gelir; API anahtarı gerekmez.\n" +
            "• Tam ekran algılandığında her şey uyur.\n\n" +
            "Yol haritası:\n" +
            "  Faz 1 ✓  Mimari, oyun modu motoru, Dinamik Çentik + medya oynatıcı\n" +
            "  Faz 2 ✓  Yüzen hap Dock + sistem tepsisi + görev çubuğu yönetimi\n" +
            "  Faz 3    Masaüstü cam widget'ları (sistem monitörü, takvim)\n" +
            "  Faz 4    Çoklu monitör profilleri ve optimizasyon", 13, null, "Glass.FgDim");
        d.TextWrapping = TextWrapping.Wrap;
        d.TextTrimming = TextTrimming.None;
        p.Children.Add(Card(d));
        var log = Ui.PillButton("Log dosyasını aç", () => Launch(Path.Combine(SettingsService.Folder, "log.txt")));
        p.Children.Add(log);
        return p;
    }

    // ================================================================ yardımcılar
    private static void Launch(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Error($"Açılamadı: {target}", ex); }
    }

    private void CreateDesktopShortcut()
    {
        try
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("exe yolu yok");
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var lnkPath = Path.Combine(desktop, "GlassShell.lnk");
            var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell yok");
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic lnk = shell.CreateShortcut(lnkPath);
            lnk.TargetPath = exe;
            lnk.Arguments = "--settings";
            lnk.WorkingDirectory = Path.GetDirectoryName(exe);
            lnk.Description = "GlassShell ayarları";
            lnk.IconLocation = exe + ",0";
            lnk.Save();
            MessageBox.Show(this, "Masaüstüne \"GlassShell\" kısayolu oluşturuldu.\nGlassShell çalışırken kısayola tıklamak bu ayarlar penceresini açar.",
                "GlassShell", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Log.Error("Kısayol oluşturulamadı", ex);
            MessageBox.Show(this, "Kısayol oluşturulamadı: " + ex.Message, "GlassShell", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
