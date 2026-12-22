namespace MacMode.Core;

/// <summary>Bir uygulama ikonunun squircle içinde nasıl gösterileceğine karar verir.</summary>
public readonly record struct IconShape(double X, double Y, double Width, double Height, bool FullBleed, bool Light, bool Sparse = false)
{
    // Sparse: büyük boyu olmayan ikonu kabuk, ince çerçeveli boş bir karenin ortasına küçük olarak koyar.
    public static readonly IconShape Default = new(0, 0, 1, 1, false, false);

    /// <param name="bgra">Yukarıdan aşağı BGRA</param>
    public static IconShape Analyze(byte[] bgra, int w, int h)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1, solid = 0;
        double lum = 0;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                if (bgra[i + 3] < 40) continue;
                if (x < x0) x0 = x;
                if (x > x1) x1 = x;
                if (y < y0) y0 = y;
                if (y > y1) y1 = y;
                if (bgra[i + 3] < 200) continue;
                solid++;
                lum += (.114 * bgra[i] + .587 * bgra[i + 1] + .299 * bgra[i + 2]) / 255;
            }
        if (x1 < 0) return Default;
        double bw = x1 - x0 + 1, bh = y1 - y0 + 1;
        // Daire kutunun %78,5'ini, yuvarlatılmış kare %90'dan fazlasını doldurur
        var coverage = solid / (bw * bh);
        var square = Math.Abs(bw - bh) <= .08 * Math.Max(bw, bh);
        var large = Math.Max(bw, bh) >= .6 * Math.Max(w, h);
        return new(x0 / (double)w, y0 / (double)h, bw / w, bh / h, square && large && coverage > .9, solid > 0 && lum / solid > .86, large && coverage < .16);
    }
}
