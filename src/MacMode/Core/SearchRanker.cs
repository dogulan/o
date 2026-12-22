namespace MacMode.Core;

/// <summary>Türkçe karaktere duyarsız, kısaltma destekleyen puanlama ("vsc" → Visual Studio Code).</summary>
public static class SearchRanker
{
    /// <summary>Küçük harfe çevirir ve ı/İ/ş/ğ/ç/ö/ü gibi harfleri sadeleştirir. Uzunluk korunur.</summary>
    public static string Fold(string s) => string.Create(s.Length, s, static (span, src) =>
    {
        for (var i = 0; i < src.Length; i++)
        {
            span[i] = src[i] switch
            {
                'ı' or 'İ' or 'I' or 'î' or 'Î' => 'i',
                'ş' or 'Ş' => 's',
                'ğ' or 'Ğ' => 'g',
                'ç' or 'Ç' => 'c',
                'ö' or 'Ö' => 'o',
                'ü' or 'Ü' or 'û' or 'Û' => 'u',
                'â' or 'Â' => 'a',
                var c => char.ToLowerInvariant(c),
            };
        }
    });

    /// <summary>0 = eşleşme yok; büyük olan daha iyi. Girdiler <see cref="Fold"/> ile sadeleştirilmiş olmalı.</summary>
    public static int Score(string query, string candidate)
    {
        if (query.Length == 0 || query.Length > candidate.Length) return 0;
        if (candidate == query) return 1000;
        if (candidate.StartsWith(query, StringComparison.Ordinal)) return 900 - Math.Min(candidate.Length - query.Length, 90);

        var idx = candidate.IndexOf(query, StringComparison.Ordinal);
        for (var i = idx; i >= 0; i = candidate.IndexOf(query, i + 1, StringComparison.Ordinal))
            if (IsWordStart(candidate, i)) return 750 - Math.Min(i, 90);
        if (query.Length >= 2 && MatchesInitials(query, candidate)) return 640 - Math.Min(candidate.Length, 60);
        if (idx >= 0 && query.Length >= 2) return 500 - Math.Min(idx, 90);
        return 0;
    }

    private static bool IsWordStart(string s, int i) => i == 0 || !char.IsLetterOrDigit(s[i - 1]);

    private static bool MatchesInitials(string query, string candidate)
    {
        var q = 0;
        for (var i = 0; i < candidate.Length && q < query.Length; i++)
            if (char.IsLetterOrDigit(candidate[i]) && IsWordStart(candidate, i))
            {
                if (candidate[i] != query[q]) return false;
                q++;
            }
        return q == query.Length;
    }
}
