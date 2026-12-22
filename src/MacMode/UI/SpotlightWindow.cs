using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>Ekranın ortasındaki arama: hesap, uygulamalar, komutlar ve ayarlar, dosyalar, web.</summary>
internal sealed class SpotlightWindow : ShellWindow
{
    private const double Pad = 40, Wide = 640, Field = 56, RowHeight = 42, MaxList = 470;
    // macOS 27: Spotlight her görünümde koyu camdır
    private static readonly Brush Ink = Theme.B(0xF5FFFFFF), Sub = Theme.B(0x99FFFFFF), Faint = Theme.B(0x73FFFFFF);

    /// <param name="Reveal">Ctrl+Enter: dosyanın klasörünü göster</param>
    private sealed record Result(string Section, string Title, string Detail, Action<Image> Icon, Action Run, Action? Reveal = null);

    private readonly MonitorInfo _monitor;
    private readonly Engine _engine;
    private readonly FileSearch _files = new();
    private readonly TextBox _box;
    private readonly TextBlock _hint;
    private readonly StackPanel _list = new() { Margin = new Thickness(8, 6, 8, 8) };
    private readonly ScrollViewer _scroll;
    private readonly Border _line = new() { Height = 1, Background = Theme.Hairline, Visibility = Visibility.Collapsed };
    private readonly Grid _panel;
    private readonly ImageBrush? _glass;
    private readonly DispatcherTimer _debounce = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(90) };
    private readonly List<(Result Result, Border Row, List<TextBlock> Texts)> _rows = [];
    private List<FileHit> _hits = [];
    private CancellationTokenSource? _stop;
    private readonly TextBlock _inline;
    private readonly HitBorder _more;
    private int _selected;
    private bool _moved, _closing, _expanded;
    /// <summary>Sonuç seçilmeden kapatıldı.</summary>
    public Action? Cancelled { get; init; }

    public SpotlightWindow(MonitorInfo m, Engine engine) : base(activatable: true, perPixelAlpha: true)
    {
        (_monitor, _engine) = (m, engine);
        Theme.Refresh(engine.Settings.Appearance);
        _line.Background = Theme.B(0x26FFFFFF);
        Title = "Spotlight";

        double height = Field + 1 + MaxList;
        int w = m.Px(Wide), h = m.Px(height), x = m.Bounds.Left + (m.Bounds.Width - w) / 2, y = m.Bounds.Top + (int)(m.Bounds.Height * .2), pad = m.Px(Pad);
        h = Math.Min(h, m.Bounds.Bottom - y - m.Px(20));
        var shot = Glass.Capture(new RECT(x, y, x + w, y + h), dark: true);
        if (shot != null) _glass = new ImageBrush(shot) { Stretch = Stretch.Fill };

        _box = new TextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Ink, CaretBrush = Ink, FontSize = 21, VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(50, 0, 22, 1), FocusVisualStyle = null, FontFamily = Theme.Font,
        };
        System.Windows.Automation.AutomationProperties.SetName(_box, "Spotlight araması");
        _hint = Ui.Text("Ara ya da Sor", 21, Faint);
        _hint.Margin = new Thickness(53, 0, 0, 1);
        _hint.IsHitTestVisible = false;
        _inline = Ui.Text(" — Siri'ye Sor", 21, Faint);
        _inline.IsHitTestVisible = false;
        _inline.HorizontalAlignment = HorizontalAlignment.Left;
        _inline.Visibility = Visibility.Collapsed;
        _more = new HitBorder
        {
            Height = 32, CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 0, 16, 1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, Pad + Field + 12, 0, 0), Background = Theme.B(0xD91C1C20), BorderBrush = Theme.B(0x59FFFFFF), BorderThickness = new Thickness(.8), Child = Ui.Text("Sonuçları Göster", 13, Ink, FontWeights.Medium),
        };
        System.Windows.Automation.AutomationProperties.SetName(_more, "Sonuçları Göster");
        Ui.OnClick(_more, () => { Expand(); _box.Focus(); });
        var lens = Glyph.Make("search", 23, Sub);
        lens.HorizontalAlignment = HorizontalAlignment.Left;
        lens.Margin = new Thickness(16, 0, 0, 0);
        _scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, MaxHeight = h / m.Scale - Field - 1, Visibility = Visibility.Collapsed };

        var r = new CornerRadius(Field / 2);
        var tint = Math.Clamp(engine.Settings.GlassTint, 0, 1);
        _panel = new Grid
        {
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Pad), Opacity = 0,
            Children =
            {
                new Border { CornerRadius = r, Background = Theme.B(0xFF1B1B1F), Effect = new DropShadowEffect { BlurRadius = 36, ShadowDepth = 9, Direction = 270, Opacity = .42 } },
                new Border { CornerRadius = r, Background = (Brush?)_glass ?? Theme.B(0xFF1B1B1F) },
                Ui.Lens(shot, Field / 2),
                new Border { CornerRadius = r, Background = Theme.B((uint)(0x96 + 0x60 * tint) << 24 | 0x131316), BorderBrush = Theme.B(0x66000000), BorderThickness = new Thickness(.8) },
                new Border { CornerRadius = new CornerRadius(Field / 2 - .8), Margin = new Thickness(.8), BorderBrush = Theme.B(0x40FFFFFF), BorderThickness = new Thickness(.9) },
                new StackPanel { Children = { new Grid { Height = Field, Children = { lens, _hint, _inline, _box } }, _line, _scroll } },
            },
        };
        // Cam, panel uzadıkça arkasındaki gerçek bölgeyi göstersin
        _panel.SizeChanged += (_, _) => { if (_glass != null) _glass.Viewbox = new Rect(0, 0, 1, Math.Min(1, _panel.ActualHeight * m.Scale / h)); };
        Content = new Grid { Children = { _panel, _more } };
        Place(new RECT(x - pad, y - pad, x + w + pad, y + h + pad));

        _debounce.Tick += (_, _) => { _debounce.Stop(); SearchFiles(); };
        _box.TextChanged += (_, _) => OnText();
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => Dismiss();
    }

    public void Open()
    {
        Show();
        Native.SetForegroundWindow(Hwnd);
        Activate();
        _box.Focus();
        var zoom = new ScaleTransform(1, 1);
        (_panel.RenderTransform, _panel.RenderTransformOrigin) = (zoom, new Point(.5, 0));
        Frames.Run(220, t => { _panel.Opacity = Math.Min(1, t * 2); zoom.ScaleX = zoom.ScaleY = .93 + .07 * Frames.Spring(t); });
    }

    public void Dismiss(bool chosen = false)
    {
        if (_closing) return;
        _closing = true;
        if (!chosen && IsActive) Cancelled?.Invoke();
        _stop?.Cancel();
        _debounce.Stop();
        IsHitTestVisible = false;
        Frames.Run(120, t => _panel.Opacity = _more.Opacity = 1 - t, Close);
    }

    private void OnText()
    {
        _hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        _stop?.Cancel();
        _hits = [];
        _moved = false;
        _selected = 0;
        if (_box.Text.Length == 0) _expanded = false;
        Render();
        _debounce.Stop();
        if (_box.Text.Trim().Length >= 2) _debounce.Start();
    }

    private async void SearchFiles()
    {
        var stop = _stop = new CancellationTokenSource();
        var text = _box.Text;
        try
        {
            var sw = Stopwatch.StartNew();
            var hits = await _files.FindAsync(text, stop.Token);
            if (stop.IsCancellationRequested || _closing) return;
            if (sw.ElapsedMilliseconds > 500) Log.Info($"Dosya araması yavaş: {sw.ElapsedMilliseconds} ms");
            _hits = hits;
            Render();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Log.Error("Dosya araması", e); }
    }

    // ---- Sonuçlar ----

    private IEnumerable<(string Name, string Keywords, string Detail, string Icon, Action Run)> Commands()
    {
        void Page(string uri) => Power.Open("ms-settings:" + uri);
        yield return ("Windows Moduna Dön", "windows exit cikis geri don kapat mac mode", "Mac Mode", "finder", () => _engine.RequestExit("Spotlight"));
        yield return ("Mac Mode Ayarları", "mac mode ayarlar settings dock tercihler", "Mac Mode", "settings", _engine.OpenSettings);
        yield return ("Siri", "siri asistan sor yapay zeka", "Uygulama", "siri", () => _engine.OpenSiriApp(_monitor));
        yield return ("Görsel Zeka", "gorsel zeka ekran metin oku tara ocr kopyala", "Mac Mode", "vision", () => _engine.OpenVision(_monitor));
        yield return ("Launchpad", "launchpad uygulamalar", "Mac Mode", "launchpad", () => _engine.ToggleLaunchpad(_monitor));
        yield return ("Sistem Ayarları", "sistem ayarlari settings denetim", "Sistem", "settings", () => Page(""));
        yield return ("Wi-Fi", "wifi wi-fi kablosuz ag internet network", "Sistem Ayarları", "settings", () => Page("network-wifi"));
        yield return ("Bluetooth", "bluetooth", "Sistem Ayarları", "settings", () => Page("bluetooth"));
        yield return ("Ekranlar", "ekran display monitor cozunurluk parlaklik", "Sistem Ayarları", "settings", () => Page("display"));
        yield return ("Ses", "ses sound hoparlor mikrofon", "Sistem Ayarları", "settings", () => Page("sound"));
        yield return ("Pil", "pil batarya battery guc", "Sistem Ayarları", "settings", () => Page("batterysaver"));
        yield return ("Yazılım Güncelleme", "guncelleme update yazilim windows update", "Sistem Ayarları", "settings", () => Page("windowsupdate"));
        yield return ("Uygulamaları Kaldır", "uygulama kaldir uninstall program", "Sistem Ayarları", "settings", () => Page("appsfeatures"));
        yield return ("Ekranı Kilitle", "kilitle lock ekrani", "Sistem", "settings", Power.Lock);
        yield return ("Uyku", "uyku sleep uyut", "Sistem", "settings", Power.Sleep);
        yield return ("Çöp Sepetini Boşalt", "cop sepeti bosalt trash geri donusum", "Sistem", "trash", () => _engine.ConfirmEmptyTrash(_monitor));
    }

    private List<Result> Find(string text)
    {
        var list = new List<Result>();
        var q = SearchRanker.Fold(text);
        var siri = new Result("Siri", text, "Siri'ye Sor", i => i.Source = IconService.Named("siri"), () => _engine.OpenSiri(_monitor, ask: text));
        if (SiriFirst) list.Add(siri);
        if (Calculator.TryEvaluate(text, out var v))
        {
            var s = Calculator.Format(v, CultureInfo.GetCultureInfo("tr-TR"));
            list.Add(new("Hesap Makinesi", "= " + s, "Kopyalamak için Enter", i => i.Source = IconService.Named("calculator"), () => Log.Try("Pano", () => Clipboard.SetText(s))));
        }
        var apps = _engine.Apps.All.Select(a => (S: SearchRanker.Score(q, a.Folded), Item: new Result("Uygulamalar", a.Name, "Uygulama", i => IconService.Load(a, x => i.Source = x), () => AppIndex.Launch(a))));
        var commands = Commands().Select(c => (
            S: Math.Max(SearchRanker.Score(q, SearchRanker.Fold(c.Name)), c.Keywords.Split(' ').Max(k => q.Length >= 2 && k.StartsWith(q, StringComparison.Ordinal) ? 450 : 0)),
            Item: new Result("Ayarlar ve Komutlar", c.Name, c.Detail, i => i.Source = IconService.Named(c.Icon), c.Run)));
        var hits = apps.Concat(commands).Where(x => x.S > 0).OrderByDescending(x => x.S).ToList();
        if (hits.Count > 0 && (list.Count == 0 || SiriFirst)) { list.Add(hits[0].Item with { Section = "En İyi Sonuç" }); hits.RemoveAt(0); }
        list.AddRange(hits.Where(h => h.Item.Section == "Uygulamalar").Take(5).Select(h => h.Item));
        list.AddRange(hits.Where(h => h.Item.Section != "Uygulamalar").Take(4).Select(h => h.Item));
        list.AddRange(_hits.Select(f => new Result("Dosyalar", f.Name, Short(Path.GetDirectoryName(f.Path) ?? ""), i => IconService.LoadFile(f.Path, f.Folder, x => i.Source = x), () => Power.Open(f.Path), () => Power.Open("explorer.exe", $"/select,\"{f.Path}\""))));
        if (!SiriFirst) list.Add(siri);
        list.Add(new("Web'de Ara", $"“{text}”", "Google", i => i.Source = IconService.Named("browser"), () => Power.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(text))));
        return list;
    }

    private static string Short(string dir)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return dir.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? "~" + dir[home.Length..] : dir;
    }

    /// <summary>Yazılan şey soru ya da komut gibi: en iyi sonuç Siri.</summary>
    private bool SiriFirst => _engine.Settings.SiriFirst && SiriCommands.LooksLikeRequest(_box.Text, DateTime.Now);

    private void Expand() { _expanded = true; Render(); }

    private void Render()
    {
        var text = _box.Text.Trim();
        var results = text.Length == 0 ? [] : Find(text);
        _list.Children.Clear();
        _rows.Clear();
        var section = "";
        foreach (var r in results)
        {
            if (r.Section != section)
            {
                section = r.Section;
                var head = Ui.Text(section, 11.5, Sub, FontWeights.SemiBold);
                head.Margin = new Thickness(10, _rows.Count == 0 ? 4 : 9, 0, 3);
                _list.Children.Add(head);
            }
            AddRow(r);
        }
        var siri = _rows.Count > 0 && SiriFirst;
        var open = _rows.Count > 0 && (!siri || _expanded);
        _line.Visibility = _scroll.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _more.Visibility = siri && !open ? Visibility.Visible : Visibility.Collapsed;
        Inline(siri && !open);
        _selected = _moved ? Math.Clamp(_selected, 0, Math.Max(0, _rows.Count - 1)) : 0;
        if (_rows.Count > 0) Paint(_selected, true);
    }

    /// <summary>Yazının hemen ardına " — Siri'ye Sor" ipucu.</summary>
    private void Inline(bool show)
    {
        if (show)
        {
            _box.UpdateLayout();
            var end = _box.GetRectFromCharacterIndex(_box.Text.Length);
            show = !end.IsEmpty && end.X < Wide - 250;
            if (show) _inline.Margin = new Thickness(50 + end.X, 0, 0, 1);
        }
        _inline.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddRow(Result r)
    {
        var img = new Image { Width = 28, Height = 28, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 11, 0) };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        Log.Try("Sonuç ikonu", () => r.Icon(img));
        var title = Ui.Text(r.Title, 14.5, Ink, FontWeights.Medium);
        var detail = Ui.Text(r.Detail, 12, Sub);
        detail.MaxWidth = 270;
        detail.Margin = new Thickness(14, 0, 0, 0);
        DockPanel.SetDock(detail, Dock.Right);
        var row = new HitBorder
        {
            Height = RowHeight, CornerRadius = new CornerRadius(13), Padding = new Thickness(10, 0, 12, 0), Background = Brushes.Transparent,
            Child = new DockPanel { Children = { img, detail, title } },
        };
        System.Windows.Automation.AutomationProperties.SetName(row, r.Title);
        var index = _rows.Count;
        row.MouseMove += (_, _) => { if (_selected != index) { _moved = true; Select(index); } };
        Ui.OnClick(row, () => Run(index, false));
        _rows.Add((r, row, [title, detail]));
        _list.Children.Add(row);
    }

    private void Select(int i)
    {
        if (i < 0 || i >= _rows.Count) return;
        Paint(_selected, false);
        _selected = i;
        Paint(i, true);
        if (i == 0) _scroll.ScrollToTop(); else _rows[i].Row.BringIntoView();
    }

    private void Paint(int i, bool on)
    {
        if (i >= _rows.Count) return;
        var (_, row, texts) = _rows[i];
        row.Background = on ? Theme.Accent : Brushes.Transparent;
        texts[0].Foreground = on ? Theme.White : Ink;
        texts[1].Foreground = on ? Theme.B(0xCCFFFFFF) : Sub;
    }

    private void Run(int i, bool reveal)
    {
        if (i >= _rows.Count) return;
        var r = _rows[i].Result;
        Dismiss(chosen: true);
        (reveal && r.Reveal != null ? r.Reveal : r.Run)();
    }

    private void OnKey(object s, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: if (_box.Text.Length > 0) _box.Clear(); else Dismiss(); break;
            case Key.Down or Key.Tab when _more.Visibility == Visibility.Visible: Expand(); break;
            case Key.Down or Key.Tab: _moved = true; Select(Math.Min(_selected + 1, _rows.Count - 1)); break;
            case Key.Up: _moved = true; Select(_selected - 1); break;
            case Key.Enter: Run(_selected, (Keyboard.Modifiers & ModifierKeys.Control) != 0); break;
            default: return;
        }
        e.Handled = true;
    }
}
