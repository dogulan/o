using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GlassShell.Core;
using Windows.Media.Control;

namespace GlassShell.Services;

/// <summary>O anki medyanın anlık görüntüsü (UI thread'de okunur).</summary>
public sealed record MediaSnapshot
{
    public static readonly MediaSnapshot Empty = new();

    public bool HasMedia { get; init; }
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string Album { get; init; } = "";
    public string SourceApp { get; init; } = "";
    public BitmapSource? Cover { get; init; }
    public bool IsPlaying { get; init; }
    public bool CanPrevious { get; init; }
    public bool CanNext { get; init; }
    public bool CanSeek { get; init; }
    public TimeSpan Position { get; init; }
    public TimeSpan Duration { get; init; }
    /// <summary>Position değerinin ölçüldüğü an; oynarken aradaki süre eklenerek tahmin yapılır.</summary>
    public DateTimeOffset PositionTakenAt { get; init; }

    public TimeSpan EstimatedPosition
    {
        get
        {
            if (!IsPlaying || PositionTakenAt == default) return Position;
            var p = Position + (DateTimeOffset.Now - PositionTakenAt);
            return Duration > TimeSpan.Zero && p > Duration ? Duration : p;
        }
    }

    public string TrackKey => $"{SourceApp}|{Title}|{Artist}";
}

/// <summary>
/// Windows GlobalSystemMediaTransportControls (SMTC) köprüsü.
/// Spotify, tarayıcılar (YouTube), Medya Oynatıcı vb. API anahtarı olmadan otomatik çalışır.
/// Tamamen olay tabanlıdır: müzik yokken veya değişmezken hiç CPU harcamaz.
/// </summary>
public sealed class MediaService : IDisposable
{
    private readonly Dispatcher _ui;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private int _refreshVersion;
    private string _lastCoverKey = "";
    private BitmapSource? _lastCover;

    public MediaSnapshot Current { get; private set; } = MediaSnapshot.Empty;

    /// <summary>Medya durumu değiştiğinde UI thread üzerinde tetiklenir.</summary>
    public event Action<MediaSnapshot>? Changed;

    /// <summary>Yeni bir parça başladığında (başlık değişince) tetiklenir.</summary>
    public event Action<MediaSnapshot>? TrackChanged;

    public MediaService(Dispatcher ui) => _ui = ui;

    public async Task InitializeAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => _ui.InvokeAsync(SelectSession);
            _manager.SessionsChanged += (_, _) => _ui.InvokeAsync(SelectSession);
            SelectSession();
        }
        catch (Exception ex)
        {
            Log.Error("SMTC başlatılamadı (medya kontrolü devre dışı)", ex);
        }
    }

    private void SelectSession()
    {
        if (_manager is null) return;

        GlobalSystemMediaTransportControlsSession? next = null;
        try
        {
            next = _manager.GetCurrentSession();
            // Windows'un "güncel" oturumu duraklatılmışsa ve başka biri çalıyorsa onu tercih et.
            if (next is null || !IsPlaying(next))
            {
                var playing = _manager.GetSessions().FirstOrDefault(IsPlaying);
                if (playing is not null) next = playing;
            }
        }
        catch (Exception ex)
        {
            Log.Error("Medya oturumu seçilemedi", ex);
        }

        if (!ReferenceEquals(next, _session))
        {
            if (_session is not null)
            {
                _session.MediaPropertiesChanged -= OnSessionEvent;
                _session.PlaybackInfoChanged -= OnSessionEvent;
                _session.TimelinePropertiesChanged -= OnSessionEvent;
            }
            _session = next;
            if (_session is not null)
            {
                _session.MediaPropertiesChanged += OnSessionEvent;
                _session.PlaybackInfoChanged += OnSessionEvent;
                _session.TimelinePropertiesChanged += OnSessionEvent;
            }
        }
        _ = RefreshAsync();
    }

    private static bool IsPlaying(GlobalSystemMediaTransportControlsSession s)
    {
        try { return s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        catch { return false; }
    }

    private void OnSessionEvent(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        // WinRT olayları arka plan thread'inde gelir -> UI thread'e geç
        _ui.InvokeAsync(() =>
        {
            // Oynatma durumu değiştiğinde başka bir oturum daha uygun olabilir
            if (args is PlaybackInfoChangedEventArgs) SelectSession();
            else if (args is TimelinePropertiesChangedEventArgs) RefreshTimeline();
            else _ = RefreshAsync();
        });
    }

    private async Task RefreshAsync()
    {
        int version = ++_refreshVersion;
        var s = _session;
        if (s is null)
        {
            Publish(MediaSnapshot.Empty);
            return;
        }

        try
        {
            var props = await s.TryGetMediaPropertiesAsync();
            if (version != _refreshVersion) return; // daha yeni bir yenileme başladı

            var playback = s.GetPlaybackInfo();
            var timeline = s.GetTimelineProperties();
            var controls = playback?.Controls;

            string title = props?.Title ?? "";
            string artist = props?.Artist ?? "";
            if (string.IsNullOrWhiteSpace(artist)) artist = props?.AlbumArtist ?? "";

            string coverKey = $"{s.SourceAppUserModelId}|{title}|{artist}|{props?.AlbumTitle}";
            BitmapSource? cover = _lastCover;
            if (coverKey != _lastCoverKey)
            {
                cover = await LoadCoverAsync(props?.Thumbnail);
                if (version != _refreshVersion) return;
                _lastCover = cover;
                _lastCoverKey = coverKey;
            }

            var duration = timeline is null ? TimeSpan.Zero : timeline.EndTime - timeline.StartTime;
            var position = timeline is null ? TimeSpan.Zero : timeline.Position - timeline.StartTime;

            Publish(new MediaSnapshot
            {
                HasMedia = !string.IsNullOrWhiteSpace(title),
                Title = title,
                Artist = artist,
                Album = props?.AlbumTitle ?? "",
                SourceApp = FriendlyAppName(s.SourceAppUserModelId),
                Cover = cover,
                IsPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                CanPrevious = controls?.IsPreviousEnabled ?? false,
                CanNext = controls?.IsNextEnabled ?? false,
                CanSeek = (controls?.IsPlaybackPositionEnabled ?? false) && duration > TimeSpan.Zero,
                Position = position < TimeSpan.Zero ? TimeSpan.Zero : position,
                Duration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration,
                PositionTakenAt = timeline?.LastUpdatedTime ?? DateTimeOffset.Now,
            });
        }
        catch (Exception ex)
        {
            // Uygulama kapanırken oturum aniden yok olabilir; sessizce boş göster.
            Log.Error("Medya bilgisi okunamadı", ex);
            Publish(MediaSnapshot.Empty);
        }
    }

    /// <summary>Sadece konum/süre değişti: medya özelliklerini ve kapağı yeniden okumaya gerek yok.</summary>
    private void RefreshTimeline()
    {
        var s = _session;
        if (s is null || !Current.HasMedia) { _ = RefreshAsync(); return; }
        try
        {
            var timeline = s.GetTimelineProperties();
            if (timeline is null) return;
            var duration = timeline.EndTime - timeline.StartTime;
            var position = timeline.Position - timeline.StartTime;
            var controls = s.GetPlaybackInfo()?.Controls;
            Publish(Current with
            {
                Position = position < TimeSpan.Zero ? TimeSpan.Zero : position,
                Duration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration,
                PositionTakenAt = timeline.LastUpdatedTime,
                CanSeek = (controls?.IsPlaybackPositionEnabled ?? false) && duration > TimeSpan.Zero,
            });
        }
        catch (Exception ex)
        {
            Log.Error("Zaman çizelgesi okunamadı", ex);
        }
    }

    private void Publish(MediaSnapshot snap)
    {
        var old = Current;
        Current = snap;
        Changed?.Invoke(snap);
        if (snap.HasMedia && snap.TrackKey != old.TrackKey)
            TrackChanged?.Invoke(snap);
    }

    private static async Task<BitmapSource?> LoadCoverAsync(Windows.Storage.Streams.IRandomAccessStreamReference? thumb)
    {
        if (thumb is null) return null;
        try
        {
            using var ras = await thumb.OpenReadAsync();
            using var src = ras.AsStreamForRead();
            var ms = new MemoryStream();
            await src.CopyToAsync(ms);
            ms.Position = 0;

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 192; // RAM tasarrufu: büyük kapakları küçültüp çöz
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (Exception ex)
        {
            Log.Error("Albüm kapağı yüklenemedi", ex);
            return null;
        }
    }

    private static string FriendlyAppName(string aumid)
    {
        if (string.IsNullOrEmpty(aumid)) return "";
        var a = aumid.ToLowerInvariant();
        if (a.Contains("spotify")) return "Spotify";
        if (a.Contains("chrome")) return "Chrome";
        if (a.Contains("msedge") || a.Contains("microsoftedge")) return "Edge";
        if (a.Contains("firefox")) return "Firefox";
        if (a.Contains("opera")) return "Opera";
        if (a.Contains("brave")) return "Brave";
        if (a.Contains("zunemusic") || a.Contains("media.player")) return "Medya Oynatıcı";
        if (a.Contains("vlc")) return "VLC";
        if (a.Contains("applemusic") || a.Contains("itunes")) return "Apple Music";
        if (a.Contains("deezer")) return "Deezer";
        var name = aumid.Split('!')[0];
        name = Path.GetFileNameWithoutExtension(name);
        int us = name.IndexOf('_');
        if (us > 0) name = name[..us];
        int dot = name.LastIndexOf('.');
        if (dot >= 0 && dot < name.Length - 1) name = name[(dot + 1)..];
        return name;
    }

    // ----------------------------------------------------------------- komutlar
    public async void PlayPause()
    {
        try { if (_session is not null) await _session.TryTogglePlayPauseAsync(); }
        catch (Exception ex) { Log.Error("Oynat/Duraklat", ex); }
    }

    public async void Next()
    {
        try { if (_session is not null) await _session.TrySkipNextAsync(); }
        catch (Exception ex) { Log.Error("Sonraki", ex); }
    }

    public async void Previous()
    {
        try { if (_session is not null) await _session.TrySkipPreviousAsync(); }
        catch (Exception ex) { Log.Error("Önceki", ex); }
    }

    public async void Seek(TimeSpan position)
    {
        try
        {
            if (_session is null) return;
            var start = _session.GetTimelineProperties()?.StartTime ?? TimeSpan.Zero;
            await _session.TryChangePlaybackPositionAsync((start + position).Ticks);
        }
        catch (Exception ex) { Log.Error("İleri/geri sarma", ex); }
    }

    public void Dispose()
    {
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnSessionEvent;
            _session.PlaybackInfoChanged -= OnSessionEvent;
            _session.TimelinePropertiesChanged -= OnSessionEvent;
            _session = null;
        }
        _manager = null;
    }
}
