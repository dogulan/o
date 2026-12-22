using System.Runtime.InteropServices;
using MacMode.Core;

namespace MacMode.Sys;

/// <summary>Ana ses düzeyi (Core Audio). Değişiklikler geri çağrıyla gelir, yoklama yoktur.</summary>
internal sealed class AudioVolume : IDisposable
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class DeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void _EnumAudioEndpoints();
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice? device);
        void _GetDevice();
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient c);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient c);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object? o);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback c);
        [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback c);
        void _GetChannelCount(); void _SetMasterVolumeLevel();
        [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid ctx);
        void _GetMasterVolumeLevel();
        [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        void _SetChannelVolumeLevel(); void _SetChannelVolumeLevelScalar(); void _GetChannelVolumeLevel(); void _GetChannelVolumeLevelScalar();
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }

    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolumeCallback { [PreserveSig] int OnNotify(IntPtr data); }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMNotificationClient
    {
        [PreserveSig] int OnDeviceStateChanged(IntPtr id, uint s); [PreserveSig] int OnDeviceAdded(IntPtr id); [PreserveSig] int OnDeviceRemoved(IntPtr id);
        [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, IntPtr id); [PreserveSig] int OnPropertyValueChanged(IntPtr id, Interop.PROPERTYKEY k);
    }

    private sealed class Callback(AudioVolume owner) : IAudioEndpointVolumeCallback, IMMNotificationClient
    {
        public int OnNotify(IntPtr data)
        {
            if (data != IntPtr.Zero) owner.Update(Marshal.PtrToStructure<Guid>(data) == owner._context);
            return 0;
        }
        public int OnDeviceStateChanged(IntPtr id, uint s) => 0;
        public int OnDeviceAdded(IntPtr id) => 0;
        public int OnDeviceRemoved(IntPtr id) => 0;
        public int OnDefaultDeviceChanged(int flow, int role, IntPtr id)
        {
            // COM geri çağrısı içinde aygıt açmak kilitlenebilir; dışarıda yap
            if (flow == 0 && role == 0) ThreadPool.QueueUserWorkItem(_ => { owner.Attach(); owner.Update(true); });
            return 0;
        }
        public int OnPropertyValueChanged(IntPtr id, Interop.PROPERTYKEY k) => 0;
    }

    private Guid _context = Guid.NewGuid();
    private readonly Callback _callback;
    private readonly object _gate = new();
    private IMMDeviceEnumerator? _enumerator;
    private IAudioEndpointVolume? _volume;

    public bool Available => _volume != null;
    public double Level { get; private set; }
    public bool Muted { get; private set; }
    /// <summary>true = değişikliği Mac Mode yaptı. Herhangi bir iş parçacığından gelebilir.</summary>
    public event Action<bool>? Changed;

    public AudioVolume()
    {
        _callback = new Callback(this);
        Log.Try("Ses aygıtı", () =>
        {
            _enumerator = (IMMDeviceEnumerator)new DeviceEnumerator();
            _enumerator.RegisterEndpointNotificationCallback(_callback);
        });
        Attach();
        Update(true);
    }

    private void Attach()
    {
        lock (_gate)
        {
            _volume?.UnregisterControlChangeNotify(_callback);
            _volume = null;
            if (_enumerator == null || _enumerator.GetDefaultAudioEndpoint(0, 1, out var dev) != 0 || dev == null) return;
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out var o) != 0) return;
            _volume = o as IAudioEndpointVolume;
            _volume?.RegisterControlChangeNotify(_callback);
        }
    }

    private void Update(bool own)
    {
        if (_volume is { } v)
        {
            if (v.GetMasterVolumeLevelScalar(out var l) == 0) Level = l;
            if (v.GetMute(out var m) == 0) Muted = m;
        }
        Changed?.Invoke(own);
    }

    public void Set(double level)
    {
        if (_volume is not { } v) return;
        v.SetMasterVolumeLevelScalar((float)Math.Clamp(level, 0, 1), ref _context);
        if (Muted && level > 0) v.SetMute(false, ref _context);
    }

    public void ToggleMute() => _volume?.SetMute(!Muted, ref _context);

    public void Dispose()
    {
        lock (_gate)
        {
            _volume?.UnregisterControlChangeNotify(_callback);
            _enumerator?.UnregisterEndpointNotificationCallback(_callback);
            (_volume, _enumerator) = (null, null);
        }
    }
}
