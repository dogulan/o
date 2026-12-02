using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using GlassShell.Core;
using GlassShell.Interop;

namespace GlassShell.Services;

public sealed record AudioDevice(string Id, string Name, bool IsDefault);

/// <summary>
/// Ana ses düzeyi ve ses çıkış cihazı (hoparlör / kulaklık) seçimi.
/// Sadece kullanıcı paneli açtığında sorgulanır; arka planda hiçbir şey çalışmaz.
/// </summary>
public sealed class AudioService
{
    private static Guid _ctx = Guid.Empty;
    private static Guid IID_IAudioEndpointVolume = typeof(IAudioEndpointVolume).GUID;

    private IMMDeviceEnumerator? _enumerator;
    private bool _noDeviceLogged;

    private IMMDeviceEnumerator Enumerator => _enumerator ??= (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();

    private IAudioEndpointVolume? GetDefaultVolume()
    {
        try
        {
            Enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var dev);
            dev.Activate(ref IID_IAudioEndpointVolume, CoreAudioNative.CLSCTX_ALL, IntPtr.Zero, out var o);
            return (IAudioEndpointVolume)o;
        }
        catch (Exception ex)
        {
            // Ses cihazı yoksa (ör. sunucu) her çağrıda log'u doldurmasın: bir kez yaz
            if (!_noDeviceLogged) Log.Info($"Varsayılan ses cihazı yok ({ex.Message})");
            _noDeviceLogged = true;
            return null;
        }
    }

    /// <summary>0..1 arası ana ses düzeyi (cihaz yoksa -1).</summary>
    public float GetVolume()
    {
        var v = GetDefaultVolume();
        if (v is null) return -1;
        v.GetMasterVolumeLevelScalar(out float level);
        return level;
    }

    public void SetVolume(float level)
    {
        try { GetDefaultVolume()?.SetMasterVolumeLevelScalar(Math.Clamp(level, 0f, 1f), ref _ctx); }
        catch (Exception ex) { Log.Error("Ses düzeyi ayarlanamadı", ex); }
    }

    public bool GetMute()
    {
        try
        {
            var v = GetDefaultVolume();
            if (v is null) return false;
            v.GetMute(out bool m);
            return m;
        }
        catch { return false; }
    }

    public void SetMute(bool mute)
    {
        try { GetDefaultVolume()?.SetMute(mute, ref _ctx); }
        catch (Exception ex) { Log.Error("Sessize alma", ex); }
    }

    public IReadOnlyList<AudioDevice> GetOutputDevices()
    {
        var list = new List<AudioDevice>();
        try
        {
            string defaultId = "";
            try
            {
                Enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var def);
                def.GetId(out defaultId);
            }
            catch { /* varsayılan cihaz yok */ }

            Enumerator.EnumAudioEndpoints(EDataFlow.eRender, CoreAudioNative.DEVICE_STATE_ACTIVE, out var col);
            col.GetCount(out int count);
            for (int i = 0; i < count; i++)
            {
                col.Item(i, out var dev);
                dev.GetId(out string id);
                list.Add(new AudioDevice(id, GetFriendlyName(dev), id == defaultId));
            }
        }
        catch (Exception ex)
        {
            Log.Error("Ses cihazları listelenemedi", ex);
        }
        return list;
    }

    private static string GetFriendlyName(IMMDevice dev)
    {
        try
        {
            dev.OpenPropertyStore(CoreAudioNative.STGM_READ, out var store);
            var key = CoreAudioNative.PKEY_Device_FriendlyName;
            store.GetValue(ref key, out var pv);
            try
            {
                return pv.vt == CoreAudioNative.VT_LPWSTR ? Marshal.PtrToStringUni(pv.p) ?? "Ses cihazı" : "Ses cihazı";
            }
            finally
            {
                CoreAudioNative.PropVariantClear(ref pv);
            }
        }
        catch
        {
            return "Ses cihazı";
        }
    }

    /// <summary>Varsayılan çıkış cihazını değiştir (tüm roller: konsol, multimedya, iletişim).</summary>
    public bool SetDefaultDevice(string id)
    {
        try
        {
            var policy = (IPolicyConfig)new PolicyConfigComObject();
            int hr = policy.SetDefaultEndpoint(id, ERole.eConsole);
            policy.SetDefaultEndpoint(id, ERole.eMultimedia);
            policy.SetDefaultEndpoint(id, ERole.eCommunications);
            return hr >= 0;
        }
        catch (Exception ex)
        {
            Log.Error("Ses cihazı değiştirilemedi", ex);
            return false;
        }
    }
}
