using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using MacMode.Interop;
using Microsoft.Win32;

namespace MacMode.Sys;

/// <summary>"Bu Mac Hakkında" için bilgisayarın gerçek donanım bilgileri.</summary>
internal sealed record SystemInfo(string Model, bool Laptop, string Cpu, string Gpu, string Memory, string Serial, string Windows)
{
    public static SystemInfo Read()
    {
        var cpu = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string ?? "Bilinmiyor";
        cpu = Regex.Replace(Regex.Replace(cpu, @"\((R|TM|tm|r)\)|\bCPU\b|@.*$|\b\d+-Core Processor\b|\bProcessor\b", " "), @"\s+", " ").Trim();

        var maker = Wmi("Win32_ComputerSystem", "Manufacturer").FirstOrDefault() ?? "";
        var model = Wmi("Win32_ComputerSystem", "Model").FirstOrDefault() ?? "";
        maker = Regex.Replace(maker, @"\b(Inc\.?|Corporation|Corp\.?|Co\.,? ?Ltd\.?|COMPUTER INC\.?|Technology|GmbH)\b|,", "", RegexOptions.IgnoreCase).Trim();
        if (IsPlaceholder(model)) model = Wmi("Win32_BaseBoard", "Product").FirstOrDefault(s => !IsPlaceholder(s)) ?? "Bilgisayar";
        if (IsPlaceholder(maker)) maker = "";
        var name = model.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? model : $"{maker} {model}";

        var gpus = Wmi("Win32_VideoController", "Name").Where(g => !g.Contains("Basic Display", StringComparison.OrdinalIgnoreCase) && !g.Contains("Remote", StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
        var serial = Wmi("Win32_BIOS", "SerialNumber").Concat(Wmi("Win32_BaseBoard", "SerialNumber")).FirstOrDefault(s => !IsPlaceholder(s)) ?? "Kullanılamıyor";

        ulong bytes = Native.GetPhysicallyInstalledSystemMemory(out var kb) ? kb * 1024 : 0;
        if (bytes == 0)
        {
            var m = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
            if (Native.GlobalMemoryStatusEx(ref m)) bytes = m.ullTotalPhys;
        }
        var speed = Wmi("Win32_PhysicalMemory", "ConfiguredClockSpeed").Select(s => int.TryParse(s, out var v) ? v : 0).DefaultIfEmpty().Max();
        var memory = $"{Math.Round(bytes / 1073741824.0)} GB" + (speed > 0 ? $"  {speed} MT/s" : "");

        const string nt = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        var build = Environment.OSVersion.Version.Build;
        var win = $"Windows {(build >= 22000 ? 11 : 10)} {Registry.GetValue(nt, "DisplayVersion", "")} ({build})".Replace("  ", " ");

        var laptop = Native.GetSystemPowerStatus(out var p) && (p.BatteryFlag & 128) == 0 && p.BatteryLifePercent <= 100;
        return new(name.Trim(), laptop, cpu, gpus.Count == 0 ? "Bilinmiyor" : string.Join("\n", gpus.Take(2)), memory, serial.Trim(), win);
    }

    /// <summary>Anakart üreticilerinin doldurmadan bıraktığı alanlar.</summary>
    private static bool IsPlaceholder(string s) => string.IsNullOrWhiteSpace(s) || s.Trim() is "0" or "None" or "INVALID"
        || Regex.IsMatch(s, "O\\.E\\.M|Default string|System (Product|manufacturer|Serial|Name)|Not (Applicable|Specified)", RegexOptions.IgnoreCase);

    private static List<string> Wmi(string cls, string prop)
    {
        var list = new List<string>();
        try
        {
            using var s = new ManagementObjectSearcher($"SELECT {prop} FROM {cls}");
            foreach (var o in s.Get()) using (o) if (o[prop]?.ToString() is { Length: > 0 } v) list.Add(v);
        }
        catch (Exception e) { Core.Log.Error("WMI " + cls, e); } // eksik bilgi pencereyi engellememeli
        return list;
    }
}
