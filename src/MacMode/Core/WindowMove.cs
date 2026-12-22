namespace MacMode.Core;

/// <summary>
/// Menü çubuğu ve Dock yer ayırınca Explorer bazı pencereleri kaydırır. Çıkışta yalnızca bizim
/// yüzümüzden kayan ve kullanıcının sonradan ellemediği pencereler eski yerine alınır.
/// </summary>
/// <param name="Before">Mac Mode'dan önce: sol, üst, sağ, alt</param>
/// <param name="After">Yer ayrıldıktan sonra; null = henüz ölçülmedi</param>
public sealed record WindowMove(long Hwnd, int[] Before, int[]? After = null)
{
    /// <summary>Çıkışta pencerenin duracağı yer.</summary>
    public int[] Target(int[] now, int limit) => ShouldRestore(now, limit) ? Before : now;

    /// <param name="limit">Ayrılan alanın yüksekliği (piksel): bundan büyük kayma kullanıcınındır.</param>
    public bool ShouldRestore(int[] now, int limit)
    {
        var a = After ?? now;
        if (Before.Length != 4 || a.Length != 4 || now.Length != 4 || !a.SequenceEqual(now) || a.SequenceEqual(Before)) return false;
        for (var i = 0; i < 4; i++) if (Math.Abs(a[i] - Before[i]) > limit) return false;
        return true;
    }
}
