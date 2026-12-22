using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>macOS Kontrol Merkezi paneli.</summary>
internal sealed class ControlCenter : Popover
{
    private const double Gap = 10;
    private readonly Engine _engine;
    private readonly List<Action> _refresh = [];
    private readonly MacSlider _sound = new("speaker"), _display = new("sun");

    protected override Motion Entrance => Motion.Grow;

    private ControlCenter(Engine engine) : base(20) => _engine = engine;

    public static async void Toggle(MonitorInfo m, Engine engine, MenuBarWindow bar, int right)
    {
        if (Current is ControlCenter) { CloseCurrent(); return; }
        Theme.Refresh(engine.Settings.Appearance);
        var media = await engine.Status.ReadMediaAsync();
        var c = new ControlCenter(engine);
        c.Open(m, c, c.Build(media), right, m.Bounds.Top + m.Px(MenuBarWindow.BarHeight + 6), alignRight: true);
        void Update() => c._refresh.ForEach(a => a());
        engine.Status.Changed += Update;
        c.Closed += (_, _) => engine.Status.Changed -= Update;
    }

    private static Border Card(UIElement child, double pad = 12) =>
        new() { CornerRadius = new CornerRadius(13), Background = Theme.Card, BorderBrush = Theme.B(0x14FFFFFF), BorderThickness = new Thickness(.8), Padding = new Thickness(pad), Child = child };

    private FrameworkElement Build(StatusService.MediaInfo? media)
    {
        var s = _engine.Status;
        var root = new StackPanel { Width = 312, Margin = new Thickness(12) };

        // Üst sıra: bağlantılar + (medya, hızlı düğmeler)
        var links = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        links.Children.Add(Radio("Wi-Fi", () => s.HasWifi ? Glyph.Wifi(17, Theme.White, 3, true) : Glyph.Make("ethernet", 16, Theme.White),
            () => s.HasWifi ? s.WifiOn : s.Wired, () => s.HasWifi ? (s.WifiConnected ? s.NetworkName : s.WifiOn ? "Bağlı değil" : "Kapalı") : s.Wired ? "Ethernet" : "Bağlantı yok",
            () => { if (s.HasWifi) _ = s.ToggleWifi(); else Leave("ms-settings:network-status"); }, () => s.HasWifi ? "Wi-Fi" : "Ağ"));
        links.Children.Add(Radio("Bluetooth", () => Glyph.Make("bluetooth", 16, Theme.White), () => s.BluetoothOn,
            () => !s.HasBluetooth ? "Yok" : s.BluetoothOn ? "Açık" : "Kapalı", () => { if (s.HasBluetooth) _ = s.ToggleBluetooth(); else Leave("ms-settings:bluetooth"); }));
        links.Children.Add(Radio("Paylaşım", () => Glyph.Make("share", 17, Theme.White), () => true, () => "Ayarlar…", () => Leave("ms-settings:crossdevice")));

        var side = new Grid { RowDefinitions = { new RowDefinition { Height = new GridLength(84) }, new RowDefinition { Height = new GridLength(Gap) }, new RowDefinition { Height = new GridLength(66) } } };
        side.Children.Add(Card(Media(media), 10));
        var quick = new UniformRow(Gap, Square("moon", "Koyu", () => Theme.Dark, ToggleDark), Square("camera", "Ekran Al", () => false, () => { CloseCurrent(); Power.Open("ms-screenclip:"); }));
        Grid.SetRow(quick, 2);
        side.Children.Add(quick);
        root.Children.Add(new UniformRow(Gap, Card(links), side));

        root.Children.Add(Slider("Ekran", _display));
        root.Children.Add(Slider("Ses", _sound));

        _display.IsEnabled = false;
        _display.Opacity = .45;
        _ = LoadBrightness();
        _display.Changed += v => _engine.Status.Brightness.Set(v);

        _sound.Changed += v => s.Audio.Set(v);
        _sound.Released += () => { if (_engine.Settings.VolumePop) SoundController.Play("pop"); };
        _refresh.Add(() =>
        {
            _sound.IsEnabled = s.Audio.Available;
            _sound.Opacity = s.Audio.Available ? 1 : .45;
            if (!_sound.Dragging) _sound.Value = s.Audio.Muted ? 0 : s.Audio.Level;
        });

        var back = Ui.Button("Windows Moduna Dön", () => _engine.RequestExit("Kontrol Merkezi"));
        back.Height = 32;
        back.CornerRadius = new CornerRadius(10);
        back.Margin = new Thickness(0, Gap, 0, 0);
        root.Children.Add(back);
        _refresh.ForEach(a => a());
        return root;
    }

    private static void Leave(string uri) { CloseCurrent(); Power.Open(uri); }

    private async Task LoadBrightness()
    {
        if (await _engine.Status.Brightness.ReadAsync() is not { } v) { _display.ToolTip = "Bu ekranın parlaklığı yazılımla ayarlanamıyor"; return; }
        _display.IsEnabled = true;
        _display.Opacity = 1;
        if (!_display.Dragging) _display.Value = v;
    }

    private void ToggleDark()
    {
        _engine.Settings.Appearance = Theme.Dark ? Appearance.Light : Appearance.Dark;
        CloseCurrent();
        _engine.ApplySettings(shell: true);
    }

    private FrameworkElement Radio(string title, Func<FrameworkElement> icon, Func<bool> on, Func<string> sub, Action click, Func<string>? dynamicTitle = null)
    {
        var circle = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Child = icon() };
        var name = Ui.Text(title, 12.5, Theme.Text, FontWeights.SemiBold);
        var detail = Ui.Text("", 11, Theme.SubText);
        var text = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { name, detail } };
        var row = new DockPanel { Height = 45, Background = Brushes.Transparent, Children = { circle, text } };
        System.Windows.Automation.AutomationProperties.SetName(row, title);
        Ui.OnClick(row, click);
        _refresh.Add(() =>
        {
            circle.Background = on() ? Theme.Accent : Theme.Dark ? Theme.B(0x40FFFFFF) : Theme.B(0x40000000);
            detail.Text = sub();
            if (dynamicTitle != null) { name.Text = dynamicTitle(); circle.Child = icon(); }
        });
        return row;
    }

    private static Border Square(string glyph, string label, Func<bool> on, Action click)
    {
        var active = on();
        var icon = Glyph.Make(glyph, 20, active ? Theme.White : Theme.Text);
        var text = Ui.Text(label, 10.5, active ? Theme.White : Theme.Text);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.Margin = new Thickness(0, 4, 0, 0);
        var c = Card(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { icon, text } }, 4);
        var normal = active ? Theme.Accent : Theme.Card;
        c.Background = normal;
        c.MouseEnter += (_, _) => { if (!active) c.Background = Theme.CardHover; };
        c.MouseLeave += (_, _) => c.Background = normal;
        System.Windows.Automation.AutomationProperties.SetName(c, label);
        Ui.OnClick(c, click);
        return c;
    }

    private static FrameworkElement Slider(string title, MacSlider slider)
    {
        var t = Ui.Text(title, 12, Theme.Text, FontWeights.SemiBold);
        t.Margin = new Thickness(1, 0, 0, 7);
        var c = Card(new StackPanel { Children = { t, slider } });
        c.Margin = new Thickness(0, Gap, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(slider, title);
        return c;
    }

    internal static FrameworkElement Media(StatusService.MediaInfo? m)
    {
        var title = Ui.Text(m?.Title ?? "Çalınmıyor", 12, m == null ? Theme.SubText : Theme.Text, FontWeights.SemiBold);
        var artist = Ui.Text(m?.Artist ?? "Müzik, video", 10.5, Theme.SubText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 7, 0, 0), Opacity = m == null ? .35 : 1 };
        void Add(string glyph, double size, Func<Task> act)
        {
            var host = new Border { Background = Brushes.Transparent, Padding = new Thickness(7, 2, 7, 2), Child = Glyph.Make(glyph, size, Theme.Text) };
            if (m != null) Ui.OnClick(host, async () => { try { await act(); } catch (Exception e) { Log.Error("Medya", e); } });
            buttons.Children.Add(host);
        }
        var playing = m?.Playing == true;
        Add("prev", 15, async () => await m!.Session.TrySkipPreviousAsync());
        var host = new Border { Background = Brushes.Transparent, Padding = new Thickness(7, 0, 7, 0), Child = Glyph.Make(playing ? "pause" : "play", 19, Theme.Text) };
        if (m != null)
            Ui.OnClick(host, async () =>
            {
                try { await m.Session.TryTogglePlayPauseAsync(); playing = !playing; host.Child = Glyph.Make(playing ? "pause" : "play", 19, Theme.Text); }
                catch (Exception e) { Log.Error("Medya", e); }
            });
        buttons.Children.Add(host);
        Add("next", 15, async () => await m!.Session.TrySkipNextAsync());
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, artist, buttons } };
    }

    /// <summary>Eşit genişlikli, aralıklı tek satır.</summary>
    private sealed class UniformRow : Grid
    {
        public UniformRow(double gap, params FrameworkElement[] items)
        {
            for (var i = 0; i < items.Length; i++)
            {
                if (i > 0) ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
                ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                SetColumn(items[i], i * 2);
                Children.Add(items[i]);
            }
        }
    }
}
