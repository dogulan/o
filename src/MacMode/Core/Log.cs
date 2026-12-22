namespace MacMode.Core;

public static class Log
{
    public static string Path { get; set; } = "";
    private static readonly object Gate = new();

    public static void Info(string m) => Write("BİLGİ", m);
    public static void Error(string where, Exception e) => Write("HATA ", $"{where}: {e}");

    /// <summary>Adımı çalıştırır; hata diğer adımları durdurmaz, günlüğe yazılır.</summary>
    public static bool Try(string where, Action a)
    {
        try { a(); return true; }
        catch (Exception e) { Error(where, e); return false; }
    }

    private static void Write(string level, string m)
    {
        if (Path.Length == 0) return;
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                if (File.Exists(Path) && new FileInfo(Path).Length > 512 * 1024) File.Delete(Path);
                File.AppendAllText(Path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Environment.ProcessId}] {level} {m}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
