using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassShell.Services;
using GlassShell.UI;

namespace GlassShell.Modules.Notch;

/// <summary>
/// Çentiğin "Müzik" sekmesi: kapak, şarkı/sanatçı, ilerleme çubuğu, kontroller ve ses düzeyi.
/// İlerleme zamanlayıcısı yalnızca panel görünürken VE müzik çalarken (1 sn) çalışır.
/// </summary>
public sealed class MusicPanel : Grid
{
    private readonly MediaService _media;
    private readonly AudioService _audio;
    private readonly DispatcherTimer _tick;

    private readonly Border _cover;
    private readonly TextBlock _coverGlyph;
    private readonly TextBlock _title;
    private readonly TextBlock _artist;
    private readonly TextBlock _elapsed;
    private readonly TextBlock _remaining;
    private readonly Slider _progress;
    private readonly Button _playPause;
    private readonly Button _prev;
    private readonly Button _next;
    private readonly Button _muteButton;
    private readonly Slider _volume;
    private readonly Grid _content;
    private readonly StackPanel _empty;

    private bool _active;
    private bool _seeking;
    private bool _programmatic;

    public MusicPanel(MediaService media, AudioService audio)
    {
        _media = media;
        _audio = audio;
        _tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) => UpdateProgress(_media.Current);

        // ---------------- boş durum
        _empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        _empty.Children.Add(Ui.Icon(Glyph.Music, 26, "Glass.FgFaint"));
        var emptyText = Ui.Text("Şu anda bir şey çalmıyor", 13, null, "Glass.FgDim");
        emptyText.Margin = new Thickness(0, 10, 0, 0);
        emptyText.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.Children.Add(emptyText);
        var hint = Ui.Text("Spotify, YouTube veya herhangi bir oynatıcıyı başlatın", 11.5, null, "Glass.FgFaint");
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.Margin = new Thickness(0, 4, 0, 0);
        _empty.Children.Add(hint);

        // ---------------- içerik
        _content = new Grid();
        _content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        _content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        _content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _cover = new Border
        {
            Width = 112,
            Height = 112,
            CornerRadius = new CornerRadius(14),
            VerticalAlignment = VerticalAlignment.Top,
        };
        _cover.SetResourceReference(Border.BackgroundProperty, "Glass.Hover");
        _coverGlyph = Ui.Icon(Glyph.Music, 30, "Glass.FgFaint");
        _cover.Child = _coverGlyph;
        _content.Children.Add(_cover);

        var right = new Grid();
        Grid.SetColumn(right, 2);
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });            // başlık
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });            // sanatçı
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });            // ilerleme
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });            // kontroller

        _title = Ui.Text("", 16, FontWeights.SemiBold);
        _title.FontFamily = Ui.DisplayFont;
        right.Children.Add(_title);

        _artist = Ui.Text("", 12.5, null, "Glass.FgDim");
        _artist.Margin = new Thickness(0, 2, 0, 0);
        Grid.SetRow(_artist, 1);
        right.Children.Add(_artist);

        // İlerleme çubuğu
        var prog = new Grid { Margin = new Thickness(0, 0, 0, 2) };
        prog.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        prog.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        prog.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        _elapsed = Ui.Text("0:00", 11, null, "Glass.FgDim");
        _elapsed.FontFamily = new FontFamily("Segoe UI Variable Small, Segoe UI");
        _remaining = Ui.Text("0:00", 11, null, "Glass.FgDim");
        _remaining.FontFamily = _elapsed.FontFamily;
        _remaining.TextAlignment = TextAlignment.Right;
        _remaining.HorizontalAlignment = HorizontalAlignment.Right;
        _progress = Ui.Slider(0, 1, 0);
        _progress.Margin = new Thickness(6, 0, 6, 0);
        _progress.PreviewMouseLeftButtonDown += (_, _) => _seeking = true;
        _progress.PreviewMouseLeftButtonUp += (_, _) => CommitSeek();
        _progress.LostMouseCapture += (_, _) => { if (_seeking && Mouse.LeftButton == MouseButtonState.Released) CommitSeek(); };
        _progress.ValueChanged += (_, _) => { if (_seeking) _elapsed.Text = Ui.FormatTime(TimeSpan.FromSeconds(_progress.Value)); };
        Grid.SetColumn(_progress, 1);
        Grid.SetColumn(_remaining, 2);
        prog.Children.Add(_elapsed);
        prog.Children.Add(_progress);
        prog.Children.Add(_remaining);
        Grid.SetRow(prog, 3);
        right.Children.Add(prog);

        // Kontroller
        var controls = new Grid();
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });

        var transport = new StackPanel { Orientation = Orientation.Horizontal };
        _prev = Ui.IconButton(Glyph.Previous, "Önceki", _media.Previous);
        _playPause = Ui.IconButton(Glyph.Play, "Oynat / Duraklat", _media.PlayPause, "PlayButton");
        _playPause.Margin = new Thickness(6, 0, 6, 0);
        _next = Ui.IconButton(Glyph.Next, "Sonraki", _media.Next);
        transport.Children.Add(_prev);
        transport.Children.Add(_playPause);
        transport.Children.Add(_next);
        controls.Children.Add(transport);

        _muteButton = Ui.IconButton(Glyph.Volume, "Sesi kapat / aç", ToggleMute);
        _muteButton.Width = _muteButton.Height = 30;
        _muteButton.FontSize = 13;
        Grid.SetColumn(_muteButton, 2);
        controls.Children.Add(_muteButton);

        _volume = Ui.Slider(0, 100, 50);
        _volume.ToolTip = "Ses düzeyi";
        _volume.ValueChanged += (_, e) =>
        {
            if (_programmatic) return;
            _audio.SetVolume((float)(e.NewValue / 100.0));
            UpdateMuteGlyph(false);
        };
        Grid.SetColumn(_volume, 3);
        controls.Children.Add(_volume);

        Grid.SetRow(controls, 4);
        right.Children.Add(controls);

        _content.Children.Add(right);

        Children.Add(_content);
        Children.Add(_empty);
        Update(MediaSnapshot.Empty);
    }

    private void CommitSeek()
    {
        if (!_seeking) return;
        _seeking = false;
        if (_media.Current.CanSeek)
            _media.Seek(TimeSpan.FromSeconds(_progress.Value));
    }

    private void ToggleMute()
    {
        bool m = !_audio.GetMute();
        _audio.SetMute(m);
        UpdateMuteGlyph(m);
    }

    private void UpdateMuteGlyph(bool muted) => _muteButton.Content = muted ? Glyph.Mute : Glyph.Volume;

    /// <summary>Panel görünür hale geldi / gizlendi.</summary>
    public void SetActive(bool active)
    {
        _active = active;
        if (active)
        {
            float v = _audio.GetVolume();
            _programmatic = true;
            _volume.IsEnabled = v >= 0;
            _volume.Value = Math.Max(0, v) * 100;
            _programmatic = false;
            UpdateMuteGlyph(_audio.GetMute());
            Update(_media.Current);
        }
        else
        {
            _tick.Stop();
        }
    }

    public void Update(MediaSnapshot m)
    {
        _content.Visibility = m.HasMedia ? Visibility.Visible : Visibility.Collapsed;
        _empty.Visibility = m.HasMedia ? Visibility.Collapsed : Visibility.Visible;

        _title.Text = m.Title;
        _title.ToolTip = string.IsNullOrEmpty(m.Album) ? m.Title : $"{m.Title} — {m.Album}";
        _artist.Text = string.IsNullOrEmpty(m.SourceApp) ? m.Artist
                     : string.IsNullOrEmpty(m.Artist) ? m.SourceApp
                     : $"{m.Artist}  ·  {m.SourceApp}";

        if (m.Cover is not null)
        {
            var brush = new ImageBrush(m.Cover) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            _cover.Background = brush;
            _cover.Child = null;
        }
        else
        {
            _cover.SetResourceReference(Border.BackgroundProperty, "Glass.Hover");
            _cover.Child = _coverGlyph;
        }

        _playPause.Content = m.IsPlaying ? Glyph.Pause : Glyph.Play;
        _prev.IsEnabled = m.CanPrevious;
        _next.IsEnabled = m.CanNext;
        _progress.IsEnabled = m.CanSeek;

        UpdateProgress(m);

        if (_active && m.IsPlaying && m.Duration > TimeSpan.Zero) _tick.Start();
        else _tick.Stop();
    }

    private void UpdateProgress(MediaSnapshot m)
    {
        if (_seeking) return;
        var dur = m.Duration;
        var pos = m.EstimatedPosition;
        if (dur <= TimeSpan.Zero)
        {
            _progress.Maximum = 1;
            _progress.Value = 0;
            _elapsed.Text = "";
            _remaining.Text = "";
            return;
        }
        _progress.Maximum = dur.TotalSeconds;
        _progress.Value = Math.Min(pos.TotalSeconds, dur.TotalSeconds);
        _elapsed.Text = Ui.FormatTime(pos);
        _remaining.Text = "-" + Ui.FormatTime(dur - pos);
    }
}
