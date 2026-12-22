using MacMode.Core;

namespace MacMode.Sys;

internal sealed record FileHit(string Path, string Name, bool Folder);

/// <summary>
/// Dosya araması: Windows Search dizini (milisaniyeler). Dizin kapalıysa Masaüstü, Belgeler, İndirilenler,
/// Resimler, Müzik ve Videolar bir kez taranıp bellekte aranır; liste Spotlight kapanınca bırakılır.
/// </summary>
internal sealed class FileSearch
{
    private const int Limit = 8;
    private static bool _indexBroken;
    private List<(FileHit Hit, string Folded)>? _scan;
    private readonly object _lock = new();

    public Task<List<FileHit>> FindAsync(string text, CancellationToken stop) => Task.Run(() =>
    {
        var words = SearchQuery.Words(text);
        if (words.Length == 0) return [];
        if (!_indexBroken)
        {
            try { return Index(SearchQuery.Sql(words, Limit * 3), stop); }
            catch (Exception e)
            {
                _indexBroken = true;
                Log.Info("Windows Search kullanılamıyor, klasör taramasına geçildi: " + e.Message);
            }
        }
        return Scan(text, stop);
    }, stop);

    private static List<FileHit> Index(string sql, CancellationToken stop)
    {
        dynamic con = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Connection", true)!)!;
        var list = new List<FileHit>();
        try
        {
            con.ConnectionTimeout = 2;
            con.CommandTimeout = 2;
            con.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            dynamic rs = con.Execute(sql);
            while (!(bool)rs.EOF && list.Count < Limit && !stop.IsCancellationRequested)
            {
                var path = SearchQuery.PathFromUrl(rs.Fields.Item(0).Value as string);
                var folder = "Directory".Equals(rs.Fields.Item(1).Value as string, StringComparison.OrdinalIgnoreCase);
                rs.MoveNext();
                if (path == null || path.Contains(@"\AppData\", StringComparison.OrdinalIgnoreCase) || !(folder ? Directory.Exists(path) : File.Exists(path))) continue;
                list.Add(new(path, Path.GetFileName(path), folder));
            }
            rs.Close();
        }
        finally { Log.Try("Arama bağlantısı", () => { if ((int)con.State != 0) con.Close(); }); }
        return list;
    }

    private List<FileHit> Scan(string text, CancellationToken stop)
    {
        lock (_lock) _scan ??= Collect();
        var q = SearchRanker.Fold(text.Trim());
        return [.. _scan.Select(f => (f.Hit, S: stop.IsCancellationRequested ? 0 : SearchRanker.Score(q, f.Folded))).Where(x => x.S > 0).OrderByDescending(x => x.S).Take(Limit).Select(x => x.Hit)];
    }

    private static List<(FileHit, string)> Collect()
    {
        var list = new List<(FileHit, string)>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos }
            .Select(Environment.GetFolderPath).Append(Path.Combine(home, "Downloads")).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
        var o = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 6, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
        foreach (var root in roots)
            Log.Try("Tarama: " + root, () =>
            {
                foreach (var f in new DirectoryInfo(root).EnumerateFileSystemInfos("*", o))
                {
                    if (list.Count >= 40000) return;
                    list.Add((new(f.FullName, f.Name, f is DirectoryInfo), SearchRanker.Fold(f.Name)));
                }
            });
        return list;
    }
}
