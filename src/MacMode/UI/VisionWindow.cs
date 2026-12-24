using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>
/// Görsel Zeka: ekran donar, kullanıcı bir alan seçer. Metin bu bilgisayarda okunur; seçim, kullanıcı bir düğmeye
/// basmadıkça hiçbir yere gönderilmez.
/// </summary>
internal sealed class VisionWindow : ShellWindow
{
    private readonly MonitorInfo _monitor;
    private readonly Engine _engine;
    private readonly BitmapSource _shot;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent };
    private readonly System.Windows.Shapes.Path _shade = new() { Fill = Theme.B(0x73000000), IsHitTestVisible = false };
    private readonly Border _frame = new() { BorderThickness = new Thickness(2.5), CornerRadius = new CornerRadius(10), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Border _tip;
    private FrameworkElement? _bar;
    private Point? _from;
    private Rect _area;
    private string? _text;
    private bool _closing;
    public Action? Cancelled { get; init; }

    public VisionWindow(MonitorInfo m, Engine engine) : base(activatable: true, perPixelAlpha: false)
    {
        (_monitor, _engine) = (m, engine);
        Title = "Görsel Zeka";
        Cursor = Cursors.Cross;
        var b = m.Bounds;
        var px = ScreenGrab.Screen(b) ?? throw new InvalidOperationException("Ekran görüntüsü alınamadı");
        _shot = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgr32, null, px, b.Width * 4);
        _shot.Freeze();
        _frame.BorderBrush = new LinearGradientBrush(Theme.C(0xFF5B8CFF), Theme.C(0xFFFF6FA3), 35);
        _tip = Capsule(Ui.Text("Bir alan seçin", 14, Theme.White, FontWeights.Medium), new Thickness(20, 9, 20, 10));
        _tip.IsHitTestVisible = false;
        var tip = new Border { Child = _tip, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 60, 0, 0), IsHitTestVisible = false };
        var close = Ui.Round("close", 34, Theme.White, Theme.B(0xB31C1C20), () => Leave(true), "Kapat");
        (close.HorizontalAlignment, close.VerticalAlignment, close.Margin, close.Cursor) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 58, 24, 0), Cursors.Arrow);
        _canvas.Children.Add(_frame);
        Content = new Grid { Children = { new Image { Source = _shot, Stretch = Stretch.Fill }, _shade, _canvas, tip, close } };
        _canvas.MouseLeftButtonDown += (_, e) => { Clear(); _from = e.GetPosition(_canvas); _canvas.CaptureMouse(); };
        _canvas.MouseMove += (_, e) => { if (_from is { } f) Select(new Rect(f, e.GetPosition(_canvas))); };
        _canvas.MouseLeftButtonUp += (_, _) =>
        {
            if (_from == null) return;
            _from = null;
            _canvas.ReleaseMouseCapture();
            if (_area.Width < 12 || _area.Height < 12) { Clear(); return; }
            ShowBar();
        };
        MouseRightButtonUp += (_, _) => Leave(true);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Leave(true); } };
        SizeChanged += (_, _) => Shade();
        Place(b);
    }

    public void Open()
    {
        Show();
        Native.SetForegroundWindow(Hwnd);
        Activate();
        Focus();
        Frames.Run(180, t => _shade.Opacity = t);
    }

    private static Border Capsule(UIElement child, Thickness pad) => new()
    {
        CornerRadius = new CornerRadius(22), Background = Theme.B(0xE01A1A1E), BorderBrush = Theme.B(0x4DFFFFFF), BorderThickness = new Thickness(.8), Padding = pad, Child = child,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 5, Direction = 270, Opacity = .4 },
    };

    private void Clear()
    {
        _area = Rect.Empty;
        _text = null;
        _frame.Visibility = Visibility.Collapsed;
        if (_bar != null) _canvas.Children.Remove(_bar);
        _bar = null;
        _tip.Visibility = Visibility.Visible;
        Shade();
    }

    private void Select(Rect r)
    {
        r.Intersect(new Rect(0, 0, _canvas.ActualWidth, _canvas.ActualHeight));
        if (r.IsEmpty) return;
        _area = r;
        _tip.Visibility = Visibility.Collapsed;
        (_frame.Visibility, _frame.Width, _frame.Height) = (Visibility.Visible, r.Width + 5, r.Height + 5);
        Canvas.SetLeft(_frame, r.X - 2.5);
        Canvas.SetTop(_frame, r.Y - 2.5);
        Shade();
    }

    private void Shade()
    {
        var all = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        _shade.Data = _area.IsEmpty || _area.Width == 0 ? all : new CombinedGeometry(GeometryCombineMode.Exclude, all, new RectangleGeometry(_area, 8, 8));
    }

    private BitmapSource Crop()
    {
        double kx = _shot.PixelWidth / ActualWidth, ky = _shot.PixelHeight / ActualHeight;
        var x = Math.Clamp((int)(_area.X * kx), 0, _shot.PixelWidth - 1);
        var y = Math.Clamp((int)(_area.Y * ky), 0, _shot.PixelHeight - 1);
        return new CroppedBitmap(_shot, new Int32Rect(x, y, Math.Clamp((int)(_area.Width * kx), 1, _shot.PixelWidth - x), Math.Clamp((int)(_area.Height * ky), 1, _shot.PixelHeight - y)));
    }

    private async void ShowBar()
    {
        var area = _area;
        var preview = new TextBlock { Text = "Metin okunuyor…", FontSize = 12, Foreground = Theme.B(0xB3FFFFFF), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(14, 0, 14, 4) };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var needText = new List<Border>();
        void Add(string glyph, string label, Action act, bool text = false)
        {
            var b = new HitBorder
            {
                CornerRadius = new CornerRadius(15), Padding = new Thickness(11, 6, 13, 7), Background = Brushes.Transparent,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { new Border { Child = Glyph.Make(glyph, 16, Theme.White), Margin = new Thickness(0, 0, 7, 0) }, Ui.Text(label, 13, Theme.White, FontWeights.Medium) } },
            };
            b.MouseEnter += (_, _) => b.Background = Theme.B(0x33FFFFFF);
            b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonDown += (_, e) => e.Handled = true;
            System.Windows.Automation.AutomationProperties.SetName(b, label);
            Ui.OnClick(b, act);
            if (text) { b.Opacity = .35; b.IsEnabled = false; needText.Add(b); }
            row.Children.Add(b);
        }
        Add("siri", "Siri'ye Sor", () => { var t = _text!; Leave(false); _engine.OpenSiri(_monitor, draft: t); }, text: true);
        Add("text", "Metni Kopyala", () => Copy(() => Clipboard.SetText(_text!), "Metin kopyalandı", _text!.Split('\n')[0].Trim()), text: true);
        Add("globe", "Çevir", () => { var t = _text!; Leave(false); Power.Open("https://translate.google.com/?sl=auto&tl=tr&op=translate&text=" + Uri.EscapeDataString(t.Length > 1500 ? t[..1500] : t)); }, text: true);
        Add("search", "Görsel Ara", () => { Copy(() => Clipboard.SetImage(Crop()), "Görsel kopyalandı", "Açılan sayfada Ctrl+V ile yapıştırın"); Power.Open("https://lens.google.com/"); });
        Add("copy", "Kopyala", () => Copy(() => Clipboard.SetImage(Crop()), "Görsel kopyalandı", "Dilediğiniz yere yapıştırın"));
        Add("save", "Kaydet", Save);
        var bar = Capsule(new StackPanel { Children = { preview, row } }, new Thickness(7, 9, 7, 7));
        bar.Cursor = Cursors.Arrow;
        bar.MouseLeftButtonDown += (_, e) => e.Handled = true;
        System.Windows.Documents.TextElement.SetFontFamily(bar, Theme.Font);
        _bar = bar;
        _canvas.Children.Add(bar);
        bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = bar.DesiredSize.Width, h = bar.DesiredSize.Height;
        var top = area.Bottom + 14 + h < ActualHeight - 12 ? area.Bottom + 14 : area.Top - h - 14 > 50 ? area.Top - h - 14 : ActualHeight - h - 24;
        Canvas.SetLeft(bar, Math.Clamp(area.X + area.Width / 2 - w / 2, 12, Math.Max(12, ActualWidth - w - 12)));
        Canvas.SetTop(bar, top);
        Frames.Run(200, t => bar.Opacity = t);

        // Küçük ekran yazıları iki kat büyütülünce daha doğru okunur
        var crop = Crop();
        BitmapSource big = crop.PixelWidth < 2000 && crop.PixelHeight < 2000 ? new TransformedBitmap(crop, new ScaleTransform(2, 2)) : crop;
        var px = Glass.Pixels(big, out var pw, out var ph);
        var read = await Task.Run(() => ScreenText.ReadAsync(px, pw, ph));
        if (_bar != bar || _closing) return;
        _text = read;
        preview.Text = read == null ? "Bu Windows'ta metin tanıma dili yüklü değil" : read.Length == 0 ? "Seçimde metin bulunamadı" : "“" + read.ReplaceLineEndings(" ") + "”";
        if (string.IsNullOrEmpty(read)) return;
        needText.ForEach(b => (b.Opacity, b.IsEnabled) = (1, true));
    }

    private void Copy(Action copy, string title, string detail)
    {
        var ok = Log.Try("Pano", copy);
        Leave(false);
        BannerWindow.Show(_monitor, ok ? title : "Kopyalanamadı", ok ? detail : "Pano başka bir uygulama tarafından kullanılıyor", "vision", 5);
    }

    private void Save()
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"Ekran Resmi {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
        var crop = Crop();
        var ok = Log.Try("Ekran resmi", () =>
        {
            using var fs = File.Create(file);
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(crop) } };
            png.Save(fs);
        });
        Leave(false);
        BannerWindow.Show(_monitor, ok ? "Masaüstüne kaydedildi" : "Kaydedilemedi", ok ? Path.GetFileName(file) : "Masaüstü klasörüne yazılamadı", "vision", 5);
    }

    private void Leave(bool cancelled)
    {
        if (_closing) return;
        _closing = true;
        if (cancelled) Cancelled?.Invoke();
        Close();
    }
}
