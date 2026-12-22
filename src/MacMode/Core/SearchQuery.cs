namespace MacMode.Core;

/// <summary>Kullanıcı metninden güvenli Windows Search sorgusu üretir.</summary>
public static class SearchQuery
{
    /// <summary>Yalnızca harf ve rakamlardan oluşan sözcükler; tırnak ve joker gibi her şey ayırıcı sayılır, böylece sorguya kaçamaz.</summary>
    public static string[] Words(string text)
    {
        var clean = new string([.. text.Select(c => char.IsLetterOrDigit(c) ? c : ' ')]);
        return [.. clean.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6)];
    }

    /// <summary>"file:C:/Users/a b.txt" → yol. ItemPathDisplay kullanılmaz: Türkçe Windows'ta "C:\Kullanıcılar" gibi var olmayan yol döndürür.</summary>
    public static string? PathFromUrl(string? url) =>
        url != null && url.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? url[5..].TrimStart('/').Replace('/', '\\') : null;

    public static string Sql(string[] words, int limit) =>
        $"SELECT TOP {limit} System.ItemUrl, System.ItemType FROM SystemIndex WHERE scope='file:' AND "
        + string.Join(" AND ", words.Select(w => $"CONTAINS(System.FileName, '\"{w}*\"')"))
        + " ORDER BY System.DateModified DESC";
}
