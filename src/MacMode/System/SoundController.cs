using System.IO;
using MacMode.Core;
using MacMode.Interop;
using Microsoft.Win32;

namespace MacMode.Sys;

/// <summary>Özgün (sentezlenmiş) sesler ve Windows ses şemasının geçici olarak eşlenmesi.</summary>
internal static class SoundController
{
    private const string Apps = @"AppEvents\Schemes\Apps\";
    private static readonly (string Key, string Sound)[] Scheme =
    [
        (Apps + @".Default\Notification.Default\.Current", "notification"),
        (Apps + @".Default\Notification.IM\.Current", "notification"),
        (Apps + @".Default\Notification.Mail\.Current", "notification"),
        (Apps + @".Default\.Default\.Current", "alert"),
        (Apps + @".Default\SystemExclamation\.Current", "alert"),
        (Apps + @".Default\SystemHand\.Current", "alert"),
        (Apps + @"Explorer\EmptyRecycleBin\.Current", "trash"),
    ];

    /// <summary>Kullanıcı kendi sesini koyduysa (Data\Sounds\chime.wav) o çalınır.</summary>
    public static string? File(string name)
    {
        var custom = Path.Combine(AppPaths.Data, "Sounds", name + ".wav");
        return System.IO.File.Exists(custom) ? custom : AppPaths.Extract($"sounds/{name}.wav");
    }

    public static void Play(string name) => Log.Try("Ses: " + name, () =>
    {
        if (File(name) is { } f) Native.PlaySound(f, IntPtr.Zero, 0x20000 | 0x1 | 0x2); // FILENAME | ASYNC | NODEFAULT
    });

    public static void Stop() => Native.PlaySound(null, IntPtr.Zero, 0);

    public static void Capture(SessionSnapshot snap)
    {
        foreach (var (key, _) in Scheme) snap.Registry.Add(RegistryBackup.Capture(key, ""));
    }

    public static bool IsCaptured(SessionSnapshot s) => s.Registry.Any(r => r.Key == Scheme[0].Key);

    public static void Apply()
    {
        foreach (var (key, sound) in Scheme)
        {
            if (File(sound) is not { } f) continue;
            using var k = Registry.CurrentUser.CreateSubKey(key);
            k.SetValue("", f);
        }
    }
}
