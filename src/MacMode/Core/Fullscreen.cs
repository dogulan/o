namespace MacMode.Core;

public static class Fullscreen
{
    /// <summary>
    /// Pencere ekranın tamamını kaplıyor mu? Büyütülmüş sıradan pencere sayılmaz: onun başlık çubuğu vardır
    /// ve çalışma alanına sığar.
    /// </summary>
    /// <param name="window">Görünen çerçeve: sol, üst, sağ, alt</param>
    public static bool Covers((int L, int T, int R, int B) window, (int L, int T, int R, int B) screen, bool maximizedWithCaption) =>
        !maximizedWithCaption && window.L <= screen.L && window.T <= screen.T && window.R >= screen.R && window.B >= screen.B;
}
