using System;
using System.IO;

namespace GlassShell.Core;

/// <summary>Çok basit dosya logu: %AppData%\GlassShell\log.txt (en fazla ~512 KB).</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string PathTxt => System.IO.Path.Combine(SettingsService.Folder, "log.txt");

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? ex = null)
        => Write("HATA", ex is null ? message : $"{message}: {ex}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsService.Folder);
                var fi = new FileInfo(PathTxt);
                if (fi.Exists && fi.Length > 512 * 1024)
                    File.Move(PathTxt, PathTxt + ".old", overwrite: true);
                File.AppendAllText(PathTxt, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // log yazılamazsa uygulamayı düşürmeyelim
        }
#if DEBUG
        System.Diagnostics.Debug.WriteLine($"[{level}] {message}");
#endif
    }
}
