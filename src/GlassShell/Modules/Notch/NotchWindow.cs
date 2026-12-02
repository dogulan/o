using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using GlassShell.Core;
using GlassShell.Interop;
using GlassShell.Services;
using GlassShell.UI;

namespace GlassShell.Modules.Notch;

/// <summary>
/// Ekranın üst ortasındaki dinamik çentik.
///
/// Performans notu: Pencere her zaman "açık" boyutundadır ama şekli (pencere bölgesi) ve görünen
/// kabuk küçültülür. Böylece animasyon sırasında pencereyi yeniden boyutlandırmak gerekmez;
/// animasyon yalnızca ~220 ms boyunca kare çizer, sonra tamamen durur (boşta 0 FPS).
/// </summary>
public sealed class NotchWindow : GlassWindow
{
    private enum NotchState { Collapsed, Peek, Expanded }

    /// <summary>
    /// Bulanık modda pencerenin üst kısmı ekranın dışına taşırılır; böylece Windows 11'in
    /// yuvarlattığı üst köşeler görünmez ve çentik ekranın tepesine yapışık durur.
    /// </summary>
    private const double TopHide = 10;
    private const double ExpandedRadius = 24;
    private const double PeekWidthExtra = 150;

    private readonly MediaService _media;
    private NotchSettings _s;

    // Kabuk ve iki içerik katmanı
    private readonly Border _shell;
    private readonly Grid _collapsed;
    private readonly Grid _expanded;

    // Kapalı görünüm
    private readonly Border _miniCover;
    private readonly TextBlock _miniTitle;
    private readonly TextBlock _miniClock;
    private readonly StackPanel _miniBars;
    private readonly TextBlock _miniPaused;

    // Açık görünüm
    private readonly TextBlock _headerClock;
    private readonly TextBlock _headerDate;
    private readonly RadioButton _tabMusic, _tabTools, _tabAudio;
    private readonly MusicPanel _music;
    private readonly ToolsPanel _tools;
    private readonly AudioPanel _audioPanel;

    // Zamanlayıcılar (hepsi uykuda durur)
    private readonly DispatcherTimer _hoverTimer;
    private readonly DispatcherTimer _collapseTimer;
    private readonly DispatcherTimer _peekTimer;
    private readonly DispatcherTimer _clockTimer;

    // Animasyon durumu
    private NotchState _state = NotchState.Collapsed;
    private double _w, _h, _r;
    private double _fromW, _fromH, _fromR, _toW, _toH, _toR;
    private readonly Stopwatch _animClock = new();
    private bool _animating;
    private const double AnimMs = 230;

    private bool _suspended;
    private bool _mouseInside;
    private int _centerXPx, _topPx;
    private bool _placed;

    private static readonly CultureInfo Tr = new("tr-TR");

    public NotchWindow(MediaService media, AudioService audio, ClipboardHistory clip, NotchSettings settings)
    {
        _media = media;
        _s = settings;
        Title = "GlassShell Çentik";
        Topmost = true;

        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(settings.HoverDelayMs) };
        _hoverTimer.Tick += (_, _) => { _hoverTimer.Stop(); if (_mouseInside) Expand(); };
        _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(settings.CollapseDelayMs) };
        _collapseTimer.Tick += (_, _) => { _collapseTimer.Stop(); TryCollapse(); };
        _peekTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        _peekTimer.Tick += (_, _) => { _peekTimer.Stop(); if (_state == NotchState.Peek) AnimateTo(NotchState.Collapsed); };
        _clockTimer = new DispatcherTimer(DispatcherPriority.Background);
        _clockTimer.Tick += (_, _) => UpdateClock();

        // ---------------------------------------------------------------- kabuk
        // Layered (Ultra Performans): pencere sabit ve büyük, kabuk içinde küçülüp büyür.
        // Bulanık mod: kabuk pencereyi doldurur, pencerenin kendisi büyüyüp küçülür.
        _shell = new Border
        {
            HorizontalAlignment = Layered ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
            VerticalAlignment = Layered ? VerticalAlignment.Top : VerticalAlignment.Stretch,
            BorderThickness = Layered ? new Thickness(1, 0, 1, 1) : new Thickness(0),
            ClipToBounds = true,
        };
        _shell.SetResourceReference(Border.BackgroundProperty, "Glass.Surface");
        _shell.SetResourceReference(Border.BorderBrushProperty, "Glass.Stroke");
        _shell.MouseEnter += (_, _) => OnMouseEnterShell();
        _shell.MouseLeave += (_, _) => OnMouseLeaveShell();
        _shell.MouseLeftButtonUp += (_, _) => { if (_state != NotchState.Expanded) Expand(); };

        var layers = new Grid { Margin = new Thickness(0, Layered ? 0 : TopHide, 0, 0) };
        _shell.Child = layers;

        // ---------------------------------------------------------------- kapalı görünüm
        _collapsed = new Grid { Margin = new Thickness(6, 0, 10, 0) };
        _collapsed.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _collapsed.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _collapsed.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _miniCover = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center };
        _miniCover.SetResourceReference(Border.BackgroundProperty, "Glass.Hover");
        _collapsed.Children.Add(_miniCover);

        _miniTitle = Ui.Text("", 12, FontWeights.SemiBold);
        _miniTitle.Margin = new Thickness(10, 0, 10, 0);
        Grid.SetColumn(_miniTitle, 1);
        _collapsed.Children.Add(_miniTitle);

        _miniClock = Ui.Text("", 12.5, FontWeights.SemiBold);
        _miniClock.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetColumnSpan(_miniClock, 3);
        _collapsed.Children.Add(_miniClock);

        // Çalıyor göstergesi: 3 statik çubuk (sürekli animasyon = sürekli CPU; bilerek statik)
        _miniBars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var hgt in new[] { 7.0, 12.0, 9.0, 5.0 })
        {
            var bar = new Rectangle { Width = 3, Height = hgt, RadiusX = 1.5, RadiusY = 1.5, Margin = new Thickness(1, 0, 1, 0), VerticalAlignment = VerticalAlignment.Center };
            bar.SetResourceReference(Shape.FillProperty, "Glass.Accent");
            _miniBars.Children.Add(bar);
        }
        Grid.SetColumn(_miniBars, 2);
        _collapsed.Children.Add(_miniBars);

        _miniPaused = Ui.Icon(Glyph.Pause, 11, "Glass.FgDim");
        Grid.SetColumn(_miniPaused, 2);
        _collapsed.Children.Add(_miniPaused);

        layers.Children.Add(_collapsed);

        // ---------------------------------------------------------------- açık görünüm
        _expanded = new Grid
        {
            Width = settings.ExpandedWidth,
            Height = settings.ExpandedHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Opacity = 0,
            IsHitTestVisible = false,
        };
        _expanded.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
        _expanded.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Üst şerit: sekmeler + saat/tarih
        var header = new Grid { Margin = new Thickness(14, 8, 18, 0) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tabs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _tabMusic = Tab(Glyph.Music, "Müzik");
        _tabTools = Tab(Glyph.Clipboard, "Araçlar ve Pano");
        _tabAudio = Tab(Glyph.Headphone, "Ses çıkışı");
        tabs.Children.Add(_tabMusic);
        tabs.Children.Add(_tabTools);
        tabs.Children.Add(_tabAudio);
        var settingsBtn = Ui.IconButton(Glyph.Settings, "Ayarlar", () => App.Instance.ShowSettings());
        settingsBtn.Width = 38;
        settingsBtn.Height = 28;
        settingsBtn.FontSize = 14;
        tabs.Children.Add(settingsBtn);
        header.Children.Add(tabs);

        var timeStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _headerDate = Ui.Text("", 12, null, "Glass.FgDim");
        _headerDate.Margin = new Thickness(0, 0, 10, 0);
        _headerClock = Ui.Text("", 15, FontWeights.SemiBold);
        _headerClock.FontFamily = Ui.DisplayFont;
        timeStack.Children.Add(_headerDate);
        timeStack.Children.Add(_headerClock);
        Grid.SetColumn(timeStack, 2);
        header.Children.Add(timeStack);
        _expanded.Children.Add(header);

        // Sekme içerikleri
        var body = new Grid { Margin = new Thickness(18, 6, 18, 16) };
        Grid.SetRow(body, 1);
        _music = new MusicPanel(media, audio);
        _tools = new ToolsPanel(clip) { Visibility = Visibility.Collapsed };
        _audioPanel = new AudioPanel(audio) { Visibility = Visibility.Collapsed };
        body.Children.Add(_music);
        body.Children.Add(_tools);
        body.Children.Add(_audioPanel);
        _expanded.Children.Add(body);

        _tabMusic.IsChecked = true;
        _tabMusic.Checked += (_, _) => ShowTab(_music);
        _tabTools.Checked += (_, _) => ShowTab(_tools);
        _tabAudio.Checked += (_, _) => ShowTab(_audioPanel);

        layers.Children.Add(_expanded);

        Content = _shell;

        ApplyLayout(settings);
        _media.Changed += OnMediaChanged;
        _media.TrackChanged += OnTrackChanged;
        Loaded += (_, _) => { Reposition(); OnMediaChanged(_media.Current); UpdateClock(); };
        Closed += (_, _) =>
        {
            _media.Changed -= OnMediaChanged;
            _media.TrackChanged -= OnTrackChanged;
            StopTimers();
        };
    }

    private static RadioButton Tab(string glyph, string tip)
        => new() { Content = glyph, ToolTip = tip, GroupName = "NotchTabs", Style = Ui.Style("TabButton"), Margin = new Thickness(0, 0, 2, 0) };

    // ==================================================================== yerleşim
    /// <summary>Ayarlardan boyutları uygula (ilk açılış veya ayar değişikliği).</summary>
    public void ApplyLayout(NotchSettings s)
    {
        _s = s;
        _hoverTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(s.HoverDelayMs, 0, 2000));
        _collapseTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(s.CollapseDelayMs, 50, 5000));
        _expanded.Width = s.ExpandedWidth;
        _expanded.Height = s.ExpandedHeight;
        if (Layered)
        {
            Width = Math.Max(s.ExpandedWidth, s.CollapsedWidth + PeekWidthExtra) + 2;
            Height = s.ExpandedHeight + 2;
        }
        else if (!_placed)
        {
            // İlk gösterim için yaklaşık boyut; Reposition piksel hassasiyetinde düzeltir
            Width = s.CollapsedWidth;
            Height = s.CollapsedHeight + TopHide;
        }

        var (w, h, r) = Target(_state);
        SetGeometry(w, h, r);
        if (IsLoaded) Reposition();
    }

    public void Reposition()
    {
        if (Handle == IntPtr.Zero) return;
        var mon = Monitors.Get(_s.MonitorIndex);
        PlaceOnMonitor(mon, (m, pw, ph) =>
        {
            _centerXPx = m.Bounds.Left + m.Bounds.Width / 2;
            _topPx = m.Bounds.Top;
            _placed = true;
            int hide = Layered ? 0 : (int)Math.Round(TopHide * DpiScale);
            return (_centerXPx - pw / 2, _topPx - hide);
        });
        ApplyWindowBounds();
        Native.GetWindowRect(Handle, out var r);
        Log.Info($"Çentik yerleşti: mod={(Layered ? "Ultra Performans (layered)" : "bulanık (pencere = çentik boyutu)")}, " +
                 $"pencere={r.Width}x{r.Height} px @ {r.Left},{r.Top}, DPI ölçeği={DpiScale:0.##}");
    }

    /// <summary>Bulanık modda pencereyi görünen çentik boyutuna getirir (animasyonun her karesinde).</summary>
    private void ApplyWindowBounds()
    {
        if (Layered || !_placed) return;
        double s = DpiScale;
        int w = (int)Math.Round(_w * s);
        int h = (int)Math.Round((_h + TopHide) * s);
        SetBoundsPx(_centerXPx - w / 2, _topPx - (int)Math.Round(TopHide * s), w, h);
    }

    private (double w, double h, double r) Target(NotchState st) => st switch
    {
        NotchState.Expanded => (_s.ExpandedWidth, _s.ExpandedHeight, ExpandedRadius),
        NotchState.Peek => (_s.CollapsedWidth + PeekWidthExtra, _s.CollapsedHeight, _s.CollapsedHeight / 2),
        _ => (_s.CollapsedWidth, _s.CollapsedHeight, _s.CollapsedHeight / 2),
    };

    private void SetGeometry(double w, double h, double r)
    {
        _w = w; _h = h; _r = r;
        if (Layered)
        {
            _shell.Width = w;
            _shell.Height = h;
            _shell.CornerRadius = new CornerRadius(0, 0, r, r);
        }

        // İçerik geçişi: açıklık oranına göre iki katman arasında yumuşak geçiş
        double span = Math.Max(1, _s.ExpandedHeight - _s.CollapsedHeight);
        double p = Math.Clamp((h - _s.CollapsedHeight) / span, 0, 1);
        _collapsed.Opacity = 1 - SmoothStep(0, 0.35, p);
        _expanded.Opacity = SmoothStep(0.45, 1, p);
        _collapsed.Visibility = _collapsed.Opacity <= 0.01 ? Visibility.Hidden : Visibility.Visible;
        _expanded.IsHitTestVisible = p > 0.95;

        ApplyWindowBounds();
    }

    private static double SmoothStep(double a, double b, double x)
    {
        double t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    // ==================================================================== animasyon
    private void AnimateTo(NotchState st)
    {
        var prev = _state;
        _state = st;
        (_toW, _toH, _toR) = Target(st);
        (_fromW, _fromH, _fromR) = (_w, _h, _r);
        _animClock.Restart();
        if (!_animating)
        {
            _animating = true;
            CompositionTarget.Rendering += OnFrame;
        }

        if (st == NotchState.Expanded && prev != NotchState.Expanded) ActivateCurrentTab(true);
        if (st != NotchState.Expanded && prev == NotchState.Expanded) ActivateCurrentTab(false);
        UpdateMiniView();
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        double t = Math.Min(1, _animClock.Elapsed.TotalMilliseconds / AnimMs);
        // easeOutCubic — hızlı başlayıp yumuşak duran, "akışkan" his
        double k = 1 - Math.Pow(1 - t, 3);
        SetGeometry(Lerp(_fromW, _toW, k), Lerp(_fromH, _toH, k), Lerp(_fromR, _toR, k));
        if (t >= 1)
        {
            CompositionTarget.Rendering -= OnFrame; // animasyon bitti: artık kare çizilmez
            _animating = false;
        }
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    // ==================================================================== fare / klavye
    private void OnMouseEnterShell()
    {
        _mouseInside = true;
        _collapseTimer.Stop();
        if (_state != NotchState.Expanded)
        {
            _hoverTimer.Stop();
            _hoverTimer.Start();
        }
    }

    private void OnMouseLeaveShell()
    {
        _mouseInside = false;
        _hoverTimer.Stop();
        if (_state == NotchState.Expanded)
        {
            _collapseTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(_s.CollapseDelayMs, 50, 5000));
            _collapseTimer.Start();
        }
    }

    private void TryCollapse()
    {
        // Kaydırıcı sürüklenirken kapanma
        if (_mouseInside || Mouse.Captured is not null)
        {
            if (!_mouseInside) _collapseTimer.Start();
            return;
        }
        AnimateTo(NotchState.Collapsed);
    }

    private void Expand()
    {
        _peekTimer.Stop();
        if (_state != NotchState.Expanded) AnimateTo(NotchState.Expanded);
    }

    /// <summary>Kısayol tuşu: aç/kapat. Fare hiç gelmezse birkaç saniye sonra kendiliğinden kapanır.</summary>
    public void Toggle()
    {
        if (_suspended) return;
        if (_state == NotchState.Expanded)
        {
            AnimateTo(NotchState.Collapsed);
        }
        else
        {
            Expand();
            if (!_mouseInside)
            {
                _collapseTimer.Interval = TimeSpan.FromSeconds(5);
                _collapseTimer.Start();
            }
        }
    }

    // ==================================================================== sekmeler
    private void ShowTab(FrameworkElement panel)
    {
        foreach (var p in new FrameworkElement[] { _music, _tools, _audioPanel })
            p.Visibility = p == panel ? Visibility.Visible : Visibility.Collapsed;
        ActivateCurrentTab(_state == NotchState.Expanded);
    }

    private void ActivateCurrentTab(bool expanded)
    {
        _music.SetActive(expanded && _music.Visibility == Visibility.Visible);
        _tools.SetActive(expanded && _tools.Visibility == Visibility.Visible);
        _audioPanel.SetActive(expanded && _audioPanel.Visibility == Visibility.Visible);
    }

    // ==================================================================== medya
    private void OnMediaChanged(MediaSnapshot m)
    {
        if (_suspended) return; // uyanınca zaten yenilenecek
        _music.Update(m);
        UpdateMiniView();
    }

    private void OnTrackChanged(MediaSnapshot m)
    {
        if (_suspended || !_s.PeekOnTrackChange || _state != NotchState.Collapsed || !m.IsPlaying) return;
        AnimateTo(NotchState.Peek);
        _peekTimer.Stop();
        _peekTimer.Start();
    }

    private void UpdateMiniView()
    {
        var m = _media.Current;
        bool has = m.HasMedia;

        _miniCover.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        _miniBars.Visibility = has && m.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
        _miniPaused.Visibility = has && !m.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
        _miniClock.Visibility = has ? Visibility.Collapsed : Visibility.Visible;

        _miniTitle.Visibility = has && _state == NotchState.Peek ? Visibility.Visible : Visibility.Collapsed;
        _miniTitle.Text = string.IsNullOrEmpty(m.Artist) ? m.Title : $"{m.Title}  ·  {m.Artist}";

        if (has && m.Cover is not null)
        {
            var b = new ImageBrush(m.Cover) { Stretch = Stretch.UniformToFill };
            b.Freeze();
            _miniCover.Background = b;
        }
        else
        {
            _miniCover.SetResourceReference(Border.BackgroundProperty, "Glass.Hover");
        }
    }

    // ==================================================================== saat
    private void UpdateClock()
    {
        var now = DateTime.Now;
        _miniClock.Text = now.ToString("HH:mm", Tr);
        _headerClock.Text = now.ToString("HH:mm", Tr);
        _headerDate.Text = now.ToString("d MMMM ddd", Tr);
        // Bir sonraki dakika başına kadar uyu (saniyede bir uyanmak yerine dakikada bir)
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
            StopTimers();
            ActivateCurrentTab(false);
            if (_animating)
            {
                CompositionTarget.Rendering -= OnFrame;
                _animating = false;
            }
            _state = NotchState.Collapsed;
            var (w, h, r) = Target(NotchState.Collapsed);
            SetGeometry(w, h, r);
            Hide();
        }
        else
        {
            Show();
            Reposition();
            OnMediaChanged(_media.Current);
            UpdateClock();
        }
    }

    private void StopTimers()
    {
        _hoverTimer.Stop();
        _collapseTimer.Stop();
        _peekTimer.Stop();
        _clockTimer.Stop();
    }
}
