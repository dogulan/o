using GlassShell.Core;
using GlassShell.Services;

namespace GlassShell.Modules.Notch;

/// <summary>Dinamik Çentik modülü: pencereyi yaratır, ayarları ve uyku durumunu iletir.</summary>
public sealed class NotchModule : IModule
{
    private readonly MediaService _media;
    private readonly AudioService _audio;
    private readonly ClipboardHistory _clip;
    private NotchWindow? _window;

    public NotchModule(MediaService media, AudioService audio, ClipboardHistory clip)
    {
        _media = media;
        _audio = audio;
        _clip = clip;
    }

    public string Id => "notch";
    public string DisplayName => "Dinamik Çentik";
    public bool IsRunning => _window is not null;

    public bool IsEnabled(AppSettings s) => s.Notch.Enabled;

    public void Start()
    {
        if (_window is not null) return;
        _window = new NotchWindow(_media, _audio, _clip, App.Settings.Current.Notch);
        _window.Show();
    }

    public void Stop()
    {
        _window?.Close();
        _window = null;
    }

    public void Suspend() => _window?.SetSuspended(true);
    public void Resume() => _window?.SetSuspended(false);

    public void ApplySettings(AppSettings s) => _window?.ApplyLayout(s.Notch);

    public void Recreate()
    {
        if (_window is null) return;
        Stop();
        Start();
        if (App.Instance.Guard.IsSuspended) Suspend();
    }

    public void Toggle() => _window?.Toggle();

    public void Reposition() => _window?.Reposition();
}
