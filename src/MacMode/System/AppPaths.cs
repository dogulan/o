using System.IO;
using System.Reflection;

namespace MacMode.Sys;

public static class AppPaths
{
    public static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MacMode");
    public static readonly string Program = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "MacMode");
    public static string Settings => Path.Combine(Data, "settings.json");
    public static string Session => Path.Combine(Data, "session.json");
    public static string LogFile => Path.Combine(Data, "log.txt");
    public static string Cache => Path.Combine(Data, "Cache");
    /// <summary>Kullanıcı buraya "finder.png", "spotify.png" gibi dosyalar koyarsa o ikonlar kullanılır.</summary>
    public static string CustomIcons => Path.Combine(Data, "Icons");
    public static string Exe => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "MacMode.exe");

    /// <summary>Gömülü kaynağı önbelleğe çıkarır (sürüm değişince yenilenir) ve yolunu döndürür.</summary>
    public static string? Extract(string resource)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
        if (s == null) return null;
        var path = Path.Combine(Cache, resource.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(path) && new FileInfo(path).Length == s.Length) return path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var f = File.Create(path);
        s.CopyTo(f);
        return path;
    }

    public static IEnumerable<string> Resources(string prefix) =>
        Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal));
}
