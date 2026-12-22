namespace MacMode.Core;

/// <summary>
/// Dock büyüme matematiği. Ölçek s(d)=1+(M-1)·(1+cos(πd/R))/2 kosinüs çanıdır; ikon konumları bunun
/// kapalı biçimli integralidir. Böylece komşu ikonlar hiç çakışmaz/boşluk bırakmaz ve imlecin
/// altındaki nokta sabit kalır (titreme olmaz).
/// </summary>
public static class DockMath
{
    /// <summary>İmleçten d kadar uzaktaki noktanın, imlece göre büyütülmüş uzaklığı.</summary>
    public static double Warp(double d, double maxScale, double radius)
    {
        var c = Math.Clamp(d, -radius, radius);
        return d + (maxScale - 1) / 2 * (c + radius / Math.PI * Math.Sin(Math.PI * c / radius));
    }

    /// <summary>Bir kenarın en fazla ne kadar dışa taşabileceği (pencere payı).</summary>
    public static double MaxOverflow(double maxScale, double radius) => (maxScale - 1) / 2 * radius;

    /// <param name="intensity">0 = büyüme yok, 1 = tam. Giriş/çıkış animasyonu bununla yapılır.</param>
    public static void Layout(ReadOnlySpan<double> widths, double mouse, double maxScale, double radius,
        double intensity, Span<double> lefts, Span<double> sizes)
    {
        var scale = 1 + (maxScale - 1) * Math.Clamp(intensity, 0, 1);
        double x = 0;
        for (var i = 0; i < widths.Length; i++)
        {
            var a = mouse + Warp(x - mouse, scale, radius);
            var b = mouse + Warp(x + widths[i] - mouse, scale, radius);
            lefts[i] = a;
            sizes[i] = b - a;
            x += widths[i];
        }
    }
}
