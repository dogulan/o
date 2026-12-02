using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.Windows.Threading;
using GlassShell.Core;
using GlassShell.Interop;

namespace GlassShell.Services;

public enum NetworkKind { None, Wifi, Ethernet, Other }

/// <summary>
/// Ağ ve pil durumu. Olay tabanlı: ağ değişikliğini .NET (NotifyAddrChange), pil değişikliğini
/// Windows'un WM_POWERBROADCAST yayını bildirir. Yoklama yapılmaz.
/// </summary>
public sealed class SystemStatus
{
    private readonly Dispatcher _ui;
    private bool _listening;

    public NetworkKind Network { get; private set; }
    public bool HasBattery { get; private set; }
    public int BatteryPercent { get; private set; }
    public bool Charging { get; private set; }

    public event Action? Changed;

    public SystemStatus(Dispatcher ui) => _ui = ui;

    public void Start()
    {
        if (!_listening)
        {
            _listening = true;
            NetworkChange.NetworkAddressChanged += OnNetworkChanged;
            NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailability;
        }
        RefreshNetwork();
        RefreshPower();
    }

    public void Stop()
    {
        if (!_listening) return;
        _listening = false;
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailability;
    }

    private void OnNetworkChanged(object? s, EventArgs e) => _ui.InvokeAsync(() => { RefreshNetwork(); Changed?.Invoke(); });
    private void OnNetworkAvailability(object? s, NetworkAvailabilityEventArgs e) => OnNetworkChanged(s, e);

    /// <summary>TrayHost WM_POWERBROADCAST aldığında çağırır.</summary>
    public void OnPowerChanged()
    {
        if (!_listening) return;
        RefreshPower();
        Changed?.Invoke();
    }

    private void RefreshNetwork()
    {
        try
        {
            var up = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                            && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                            && !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
                            && !n.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase)
                            && n.GetIPProperties().GatewayAddresses.Count > 0)
                .ToList();
            Network = up.Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) ? NetworkKind.Wifi
                    : up.Any(n => n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet) ? NetworkKind.Ethernet
                    : up.Count > 0 ? NetworkKind.Other
                    : NetworkKind.None;
        }
        catch (Exception ex)
        {
            Log.Error("Ağ durumu okunamadı", ex);
            Network = NetworkKind.Other;
        }
    }

    private void RefreshPower()
    {
        if (!ShellNative.GetSystemPowerStatus(out var p)) return;
        HasBattery = p.BatteryFlag != 128 && p.BatteryFlag != 255 && p.BatteryLifePercent <= 100;
        BatteryPercent = p.BatteryLifePercent;
        Charging = p.ACLineStatus == 1;
    }
}
