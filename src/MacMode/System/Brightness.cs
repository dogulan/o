using System.Management;
using System.Runtime.InteropServices;
using MacMode.Core;
using MacMode.Interop;

namespace MacMode.Sys;

/// <summary>Dizüstü panelinde WMI, harici monitörde DDC/CI. Yavaş olabildiği için arka planda, son değer kazanacak şekilde yazılır.</summary>
internal sealed class Brightness
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    private struct PHYSICAL_MONITOR { public IntPtr Handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description; }
    [DllImport("dxva2")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
    [DllImport("dxva2")] private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] PHYSICAL_MONITOR[] p);
    [DllImport("dxva2")] private static extern bool DestroyPhysicalMonitors(uint n, PHYSICAL_MONITOR[] p);
    [DllImport("dxva2")] private static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
    [DllImport("dxva2")] private static extern bool SetMonitorBrightness(IntPtr h, uint v);

    private double _pending = -1;
    private int _busy;

    /// <summary>null = bu ekranın parlaklığı yazılımla ayarlanamıyor.</summary>
    public async Task<double?> ReadAsync() => await Task.Run(() => ReadWmi() ?? ReadDdc());

    public void Set(double v)
    {
        Volatile.Write(ref _pending, Math.Clamp(v, 0, 1));
        if (Interlocked.Exchange(ref _busy, 1) != 0) return;
        Task.Run(() =>
        {
            for (double next; (next = Interlocked.Exchange(ref _pending, -1)) >= 0;)
                Log.Try("Parlaklık", () => { if (!WriteWmi(next)) WriteDdc(next); });
            Volatile.Write(ref _busy, 0);
        });
    }

    private static double? ReadWmi()
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
            foreach (var o in s.Get()) using (o) return Convert.ToDouble(o["CurrentBrightness"]) / 100;
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or PlatformNotSupportedException or TypeInitializationException) { }
        return null;
    }

    private static bool WriteWmi(double v)
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
            var any = false;
            foreach (ManagementObject o in s.Get().Cast<ManagementObject>())
                using (o) { o.InvokeMethod("WmiSetBrightness", [0u, (byte)Math.Round(v * 100)]); any = true; }
            return any;
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or PlatformNotSupportedException or TypeInitializationException) { return false; }
    }

    private static double? ReadDdc()
    {
        double? r = null;
        Ddc(h => { if (r == null && GetMonitorBrightness(h, out var a, out var c, out var b) && b > a) r = (c - a) / (double)(b - a); });
        return r;
    }

    private static void WriteDdc(double v) =>
        Ddc(h => { if (GetMonitorBrightness(h, out var a, out _, out var b) && b > a) SetMonitorBrightness(h, (uint)Math.Round(a + v * (b - a))); });

    private static void Ddc(Action<IntPtr> f) => Log.Try("DDC/CI", () =>
    {
        foreach (var m in Monitors.All())
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(m.Handle, out var n) || n == 0) continue;
            var p = new PHYSICAL_MONITOR[n];
            if (!GetPhysicalMonitorsFromHMONITOR(m.Handle, n, p)) continue;
            try { foreach (var x in p) f(x.Handle); } finally { DestroyPhysicalMonitors(n, p); }
        }
    });
}
