using System.Diagnostics;
using MacMode.Core;
using MacMode.Interop;
using Microsoft.Win32;

namespace MacMode.Sys;

/// <param name="Id">AppUserModelID ya da "path:" + dosya yolu</param>
/// <param name="ParsingName">Kabuk adı; ikon almak ve başlatmak için</param>
internal sealed record AppEntry(string Id, string Name, string ParsingName, string? Exe, string? Aumid)
{
    public string Folded { get; } = SearchRanker.Fold(Name);
}

/// <summary>Yüklü uygulamalar: Başlat menüsünün kaynağı olan shell:AppsFolder (klasik + Store uygulamaları).</summary>
internal sealed class AppIndex
{
    private volatile IReadOnlyList<AppEntry> _all = [];
    private Dictionary<string, AppEntry> _byAumid = new(StringComparer.OrdinalIgnoreCase), _byExe = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<AppEntry> All => _all;
    /// <summary>Liste hazır (arka plan iş parçacığından gelir).</summary>
    public event Action? Loaded;

    public Task LoadAsync()
    {
        var tcs = new TaskCompletionSource();
        var t = new Thread(() =>
        {
            Log.Try("Uygulama dizini", Load);
            tcs.TrySetResult();
            Loaded?.Invoke();
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Uygulama dizini" };
        t.SetApartmentState(ApartmentState.STA); // kabuk nesneleri STA ister
        t.Start();
        return tcs.Task;
    }

    private void Load()
    {
        var sw = Stopwatch.StartNew();
        var list = new List<AppEntry>();
        foreach (var item in ShellItems.Children("shell:AppsFolder"))
        {
            var name = ShellItems.Name(item, 0);
            var aumid = ShellItems.Property(item, ShellItems.PKEY_Aumid) ?? ShellItems.Name(item, 0x80018001);
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(aumid)) continue;
            var target = ShellItems.Property(item, ShellItems.PKEY_LinkTarget);
            if (IsNoise(name, aumid, target)) continue;
            list.Add(new AppEntry(aumid, name, @"shell:AppsFolder\" + aumid, target?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true ? target : null, aumid));
        }
        if (list.Count == 0) list.AddRange(FromStartMenu());

        var culture = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), true);
        var sorted = list.DistinctBy(a => a.Name + "|" + (a.Exe ?? a.Id), StringComparer.OrdinalIgnoreCase).OrderBy(a => a.Name, culture).ToList();
        var byAumid = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
        var byExe = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in sorted)
        {
            if (a.Aumid != null) byAumid.TryAdd(a.Aumid, a);
            if (a.Exe != null) byExe.TryAdd(a.Exe, a);
        }
        (_byAumid, _byExe, _all) = (byAumid, byExe, sorted);
        Log.Info($"{sorted.Count} uygulama {sw.ElapsedMilliseconds} ms içinde dizine alındı");
    }

    private static bool IsNoise(string name, string aumid, string? target)
    {
        var n = SearchRanker.Fold(name);
        return n.Contains("uninstall") || n.Contains("kaldir") || n.StartsWith("readme") || n.EndsWith(" help") || n.EndsWith("documentation") || n.EndsWith("release notes")
            || aumid.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            || Path.GetExtension(target ?? "").ToLowerInvariant() is ".url" or ".txt" or ".htm" or ".html" or ".chm" or ".pdf" or ".rtf"
            || (target != null && Path.GetFileNameWithoutExtension(target).Equals("MacMode", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>AppsFolder yoksa Başlat menüsü kısayolları.</summary>
    private static IEnumerable<AppEntry> FromStartMenu()
    {
        var o = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var root in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs }.Select(Environment.GetFolderPath).Where(Directory.Exists))
            foreach (var f in Directory.EnumerateFiles(root, "*.lnk", o))
                if (Path.GetFileNameWithoutExtension(f) is var n && !IsNoise(n, "", null) && n != "Mac Mode")
                    yield return new AppEntry("path:" + f, n, f, null, null);
        foreach (var (exe, n) in new[] { ("notepad.exe", "Not Defteri"), ("regedit.exe", "Kayıt Defteri"), ("taskmgr.exe", "Görev Yöneticisi"), ("cmd.exe", "Komut İstemi") })
            if (Path.Combine(Environment.SystemDirectory, exe) is var p && File.Exists(p)) yield return FromFile(p, n);
    }

    public static AppEntry FromFile(string path, string? name = null) => new("path:" + path, name ?? Path.GetFileNameWithoutExtension(path), path,
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? path : null, null);

    public AppEntry? ById(string id) =>
        id.StartsWith("path:", StringComparison.Ordinal)
            ? _all.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? (File.Exists(id[5..]) ? FromFile(id[5..]) : null)
            : _byAumid.GetValueOrDefault(id);

    public AppEntry? ForWindow(string? aumid, string exe) =>
        aumid != null && _byAumid.TryGetValue(aumid, out var a) ? a : exe.Length > 0 && _byExe.TryGetValue(exe, out var b) ? b : null;

    /// <summary>Varsayılan tarayıcının exe yolu.</summary>
    public static string? DefaultBrowser()
    {
        var id = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice", "ProgId", null) as string;
        var cmd = id == null ? null : Registry.GetValue($@"HKEY_CLASSES_ROOT\{id}\shell\open\command", "", null) as string;
        if (cmd == null) return null;
        var exe = cmd.StartsWith('"') ? cmd.Split('"')[1] : cmd.Split(' ')[0];
        return File.Exists(exe) ? exe : null;
    }

    public static void Launch(AppEntry a) => Power.Open(a.ParsingName);
}
