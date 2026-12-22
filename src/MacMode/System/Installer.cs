using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using MacMode.Core;
using Microsoft.Win32;

namespace MacMode.Sys;

/// <summary>Yalnızca kullanıcı profiline kurulum: yönetici hakkı ve sistem klasörü gerekmez.</summary>
internal static class Installer
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MacMode";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static string InstalledExe => Path.Combine(AppPaths.Program, "MacMode.exe");
    private static string Desktop => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Mac Mode.lnk");
    private static string StartMenu => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Mac Mode.lnk");

    public static void Install()
    {
        var target = AppPaths.Exe;
        // Tek dosyalık yayında exe kalıcı yerine kopyalanır; geliştirme derlemesinde yerinde kullanılır.
        var singleFile = !File.Exists(Path.Combine(AppContext.BaseDirectory, "MacMode.dll"));
        if (singleFile && !string.Equals(target, InstalledExe, StringComparison.OrdinalIgnoreCase))
        {
            Directory.CreateDirectory(AppPaths.Program);
            File.Copy(target, InstalledExe, true);
            target = InstalledExe;
        }
        var icon = AppPaths.Extract("MacMode.ico") ?? target;
        foreach (var lnk in new[] { Desktop, StartMenu }) Log.Try("Kısayol", () => CreateShortcut(lnk, target, icon));

        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", "Mac Mode");
            k.SetValue("DisplayIcon", icon);
            k.SetValue("DisplayVersion", typeof(Installer).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");
            k.SetValue("Publisher", "Mac Mode");
            k.SetValue("UninstallString", $"\"{target}\" --uninstall");
            k.SetValue("NoModify", 1);
            k.SetValue("NoRepair", 1);
        }
        var s = Settings.Load(AppPaths.Settings);
        s.Installed = true;
        s.Save(AppPaths.Settings);
        Log.Info("Kuruldu: " + target);
    }

    public static void Uninstall()
    {
        SystemState.Restore();
        foreach (var lnk in new[] { Desktop, StartMenu }) Log.Try("Kısayol", () => File.Delete(lnk));
        Log.Try("Kayıt", () => Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false));
        SetAutoStart(false);
        Log.Path = "";
        // Çalışan exe kendini silemez: süreç kapandıktan sonra silinir.
        var cmd = $"/d /c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{AppPaths.Data}\"";
        if (Directory.Exists(AppPaths.Program)) cmd += $" & rmdir /s /q \"{AppPaths.Program}\"";
        Process.Start(new ProcessStartInfo("cmd.exe", cmd) { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }

    public static bool AutoStart
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("MacMode") != null; }
    }

    public static void SetAutoStart(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue("MacMode", $"\"{(File.Exists(InstalledExe) ? InstalledExe : AppPaths.Exe)}\" --start");
        else k.DeleteValue("MacMode", false);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] private class ShellLink { }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath(IntPtr f, int cch, IntPtr fd, uint flags); void GetIDList(out IntPtr p); void SetIDList(IntPtr p);
        void GetDescription(IntPtr s, int cch); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetWorkingDirectory(IntPtr s, int cch); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetArguments(IntPtr s, int cch); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetHotkey(out short k); void SetHotkey(short k); void GetShowCmd(out int c); void SetShowCmd(int c);
        void GetIconLocation(IntPtr s, int cch, out int i); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint r); void Resolve(IntPtr h, uint f);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
    }

    private static void CreateShortcut(string lnk, string target, string icon)
    {
        var o = new ShellLink();
        try
        {
            var l = (IShellLinkW)o;
            l.SetPath(target);
            l.SetWorkingDirectory(Path.GetDirectoryName(target)!);
            l.SetDescription("Windows'u macOS görünümüne geçirir. Tekrar çift tıklayınca geri döner.");
            l.SetIconLocation(icon, 0);
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)o).Save(lnk, true);
        }
        finally { Marshal.ReleaseComObject(o); }
    }
}
