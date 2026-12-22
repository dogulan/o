namespace MacMode.Core;

public readonly record struct Box(double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;
}

/// <summary>macOS "Cin" (Genie) küçültme eğrisi ve Mission Control yerleşimi.</summary>
public static class Motion
{
    private static double Clamp(double t) => Math.Clamp(t, 0, 1);
    private static double Smooth(double t) { t = Clamp(t); return t * t * (3 - 2 * t); }
    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    /// <summary>Görüntünün bir satırının (0 = üst, 1 = alt) o andaki yeri.</summary>
    /// <param name="p">0 = pencere yerinde, 1 = Dock ikonunun içinde</param>
    public static (double Left, double Right, double Y) Genie(double p, double row, Box from, Box to)
    {
        // Önce kenarlar huni gibi bükülür, alt kenar Dock'a uzanır; ardından gövde huninin içinden akar.
        double bend = Smooth(p / .45), low = Smooth(p / .55), high = Smooth((p - .25) / .75);
        var y = Lerp(Lerp(from.Y, to.Y, high), Lerp(from.Bottom, to.Bottom, low), row);
        var span = to.Y - from.Y; // huni, ikonun üst kenarında ikon genişliğine iner
        var u = span < 1 ? 1 : Smooth((y - from.Y) / span);
        return (Lerp(from.X, Lerp(from.X, to.X, u), bend), Lerp(from.Right, Lerp(from.Right, to.Right, u), bend), y);
    }

    public static (double Left, double Right, double Y) Scale(double p, double row, Box from, Box to)
    {
        var e = Smooth(p);
        return (Lerp(from.X, to.X, e), Lerp(from.Right, to.Right, e), Lerp(Lerp(from.Y, to.Y, e), Lerp(from.Bottom, to.Bottom, e), row));
    }

    /// <summary>
    /// Pencereleri örtüşmeyecek biçimde alana dağıtır: ekrandaki göreli yerleri korunur, hepsi aynı oranda küçülür.
    /// </summary>
    public static List<Box> Spread(IReadOnlyList<Box> windows, Box area, double gap)
    {
        var n = windows.Count;
        if (n == 0) return [];
        List<List<int>> best = [];
        double scale = 0;
        var byY = Enumerable.Range(0, n).OrderBy(i => windows[i].Y + windows[i].H / 2).ToList();
        for (var rows = 1; rows <= n; rows++)
        {
            var split = Enumerable.Range(0, rows).Select(r => byY.GetRange(r * n / rows, (r + 1) * n / rows - r * n / rows).OrderBy(i => windows[i].X + windows[i].W / 2).ToList()).ToList();
            var s = Math.Min((area.H - gap * (rows - 1)) / split.Sum(r => r.Max(i => windows[i].H)), split.Min(r => (area.W - gap * (r.Count - 1)) / r.Sum(i => windows[i].W)));
            if (s > scale) (scale, best) = (s, split);
        }
        scale = Math.Clamp(scale, .02, .82);
        var result = new Box[n];
        var total = best.Sum(r => r.Max(i => windows[i].H) * scale) + gap * (best.Count - 1);
        var top = area.Y + (area.H - total) / 2;
        foreach (var r in best)
        {
            double h = r.Max(i => windows[i].H) * scale, x = area.X + (area.W - r.Sum(i => windows[i].W) * scale - gap * (r.Count - 1)) / 2;
            foreach (var i in r)
            {
                double w = windows[i].W * scale, wh = windows[i].H * scale;
                result[i] = new(x, top + (h - wh) / 2, w, wh);
                x += w + gap;
            }
            top += h + gap;
        }
        return [.. result];
    }
}
