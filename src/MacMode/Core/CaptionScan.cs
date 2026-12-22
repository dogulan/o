namespace MacMode.Core;

/// <param name="FromRight">Düğme bölgesinin sol kenarının pencerenin sağ kenarına uzaklığı (piksel)</param>
/// <param name="Bottom">Bölgenin pencerenin üst kenarına göre alt sınırı (piksel)</param>
public readonly record struct CaptionButtons(int FromRight, int Bottom);

/// <summary>
/// Küçült/büyüt/kapat düğmelerinin yerini, pencereye "bu noktada ne var?" (WM_NCHITTEST) sorarak bulur.
/// Böylece Chrome, Gezgin, VS Code gibi başlığını kendisi çizen uygulamalarda da doğru yer bulunur.
/// </summary>
public static class CaptionScan
{
    public const int Failed = int.MinValue;
    private const int Min = 8, Max = 9, Close = 20, Help = 21;

    private static bool IsButton(int h) => h is Min or Max or Close or Help;

    /// <param name="hit">Pencerenin sol üstüne göre noktadaki kod; yanıt yoksa <see cref="Failed"/></param>
    public static CaptionButtons? Find(Func<int, int, int> hit, int width, double scale)
    {
        int step = Math.Max(4, (int)(6 * scale)), limit = (int)Math.Min(width - 4, 290 * scale);
        foreach (var dip in new[] { 14, 8, 20 })
        {
            var y = (int)(dip * scale);
            int first = -1, left = -1, maxLeft = -1, maxRight = -1, misses = 0;
            var others = false;
            for (var x = width - 3; x >= width - limit; x -= step)
            {
                var h = hit(x, y);
                if (h == Failed) return null;
                if (IsButton(h))
                {
                    if (first < 0) first = x;
                    left = x;
                    misses = 0;
                    if (h == Max) { if (maxRight < 0) maxRight = x; maxLeft = x; } else others = true;
                }
                else if (first >= 0) { if (++misses > 2) break; }
                else if (width - x > 110 * scale) break; // sağ köşede düğme yok
            }
            if (first < 0) continue;
            for (var i = 0; i < step && left > 0 && IsButton(hit(left - 1, y)); i++) left--;
            if (!others)
            {
                // Yalnızca "büyüt" kendini bildiriyor (yaslama menüsü için). Üç düğme eşit genişliktedir.
                for (var i = 0; i < step && IsButton(hit(maxRight + 1, y)); i++) maxRight++;
                left = Math.Max(0, left - (maxRight - left + 1));
            }
            var bottom = y;
            while (bottom < 64 * scale && IsButton(hit(first, bottom + 1))) bottom++;
            return new(width - left, bottom + 1);
        }
        return null;
    }
}
