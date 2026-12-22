using System.Windows.Threading;
using MacMode.Core;
using MacMode.Interop;
using Microsoft.Win32;
using Windows.Devices.Radios;
using Windows.Media.Control;
using Windows.Networking.Connectivity;

namespace MacMode.Sys;

/// <summary>Pil, ağ, Bluetooth, ses ve medya durumu. Tümü olay güdümlüdür; ayrıca dakikada bir tazelenir.</summary>
internal sealed class StatusService : IDisposable
{
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private Radio? _wifiRadio, _btRadio;
    private GlobalSystemMediaTransportControlsSessionManager? _media;
    private bool _disposed;

    public AudioVolume Audio { get; } = new();
    public Brightness Brightness { get; } = new();

    public int? Battery { get; private set; }
    public bool Charging { get; private set; }
    public bool HasWifi => _wifiRadio != null || WifiConnected;
    public bool WifiOn => _wifiRadio?.State == RadioState.On || WifiConnected;
    public bool WifiConnected { get; private set; }
    public bool Wired { get; private set; }
    public string NetworkName { get; private set; } = "";
    /// <summary>0-3 çubuk</summary>
    public int WifiBars { get; private set; }
    public bool HasBluetooth => _btRadio != null;
    public bool BluetoothOn => _btRadio?.State == RadioState.On;

    public event Action? Changed;
    /// <summary>Ses düzeyi klavye ya da başka bir uygulamadan değişti.</summary>
    public event Action? VolumeChangedExternally;

    public StatusService()
    {
        ReadPower();
        SystemEvents.PowerModeChanged += OnPower;
        Audio.Changed += own => _ui.BeginInvoke(() =>
        {
            if (_disposed) return;
            if (!own) VolumeChangedExternally?.Invoke();
            Changed?.Invoke();
        });
        _ = InitAsync();
    }

    private async Task InitAsync()
    {
        try
        {
            NetworkInformation.NetworkStatusChanged += OnNetwork;
            await Task.Run(ReadNetwork);
            foreach (var r in await Radio.GetRadiosAsync())
            {
                if (r.Kind == RadioKind.WiFi) _wifiRadio = r;
                else if (r.Kind == RadioKind.Bluetooth) _btRadio = r;
                else continue;
                r.StateChanged += (_, _) => Notify();
            }
        }
        catch (Exception e) { Log.Error("Ağ/radyo durumu", e); }
        try { _media = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
        catch (Exception e) { Log.Error("Medya oturumu", e); }
        Notify();
    }

    private void Notify() => _ui.BeginInvoke(() => { if (!_disposed) Changed?.Invoke(); });

    private void OnPower(object s, PowerModeChangedEventArgs e) { ReadPower(); Notify(); }

    private void OnNetwork(object? s) { Log.Try("Ağ", ReadNetwork); Notify(); }

    /// <summary>Dakika başında: sinyal gücü ve pil yüzdesi.</summary>
    public void Tick()
    {
        ReadPower();
        Task.Run(() => OnNetwork(null));
    }

    private void ReadPower()
    {
        if (!Native.GetSystemPowerStatus(out var p)) return;
        Battery = (p.BatteryFlag & 128) != 0 || p.BatteryLifePercent > 100 ? null : p.BatteryLifePercent;
        Charging = p.ACLineStatus == 1;
    }

    private void ReadNetwork()
    {
        var p = NetworkInformation.GetInternetConnectionProfile();
        WifiConnected = p?.IsWlanConnectionProfile == true;
        Wired = p != null && !WifiConnected;
        NetworkName = p?.ProfileName ?? "";
        WifiBars = WifiConnected ? Math.Clamp(((p!.GetSignalBars() ?? 5) + 1) / 2, 1, 3) : 0;
    }

    public Task ToggleWifi() => Toggle(_wifiRadio);
    public Task ToggleBluetooth() => Toggle(_btRadio);

    private static async Task Toggle(Radio? r)
    {
        if (r == null) return;
        try
        {
            if (await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed)
                await r.SetStateAsync(r.State == RadioState.On ? RadioState.Off : RadioState.On);
        }
        catch (Exception e) { Log.Error("Radyo anahtarı", e); }
    }

    public sealed record MediaInfo(string Title, string Artist, bool Playing, GlobalSystemMediaTransportControlsSession Session);

    public async Task<MediaInfo?> ReadMediaAsync()
    {
        try
        {
            if (_media?.GetCurrentSession() is not { } s) return null;
            var p = await s.TryGetMediaPropertiesAsync();
            return string.IsNullOrWhiteSpace(p?.Title) ? null
                : new MediaInfo(p.Title, p.Artist ?? "", s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing, s);
        }
        catch (Exception e) { Log.Error("Medya", e); return null; }
    }

    public void Dispose()
    {
        _disposed = true;
        SystemEvents.PowerModeChanged -= OnPower;
        Log.Try("Ağ olayı", () => NetworkInformation.NetworkStatusChanged -= OnNetwork);
        Audio.Dispose();
    }
}
