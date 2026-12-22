using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace MacMode.UI;

/// <summary>macOS tarzı, sıfırdan çizilmiş vektör ikonlar (100 birimlik ızgara). Her boyutta keskindir.</summary>
internal static class IconArt
{
    /// <summary>Sürekli eğrili "squircle" gövde (süper elips).</summary>
    public static readonly Geometry Squircle = MakeSquircle(5, 90);

    private static readonly Dictionary<string, Action<DrawingContext>> Art = new()
    {
        ["finder"] = Finder, ["launchpad"] = Launchpad, ["browser"] = Browser, ["settings"] = Settings, ["notes"] = Notes, ["mail"] = Mail,
        ["photos"] = Photos, ["music"] = Music, ["terminal"] = Terminal, ["calculator"] = Calculator, ["store"] = Store, ["clock"] = Clock,
        ["camera"] = Camera, ["activity"] = Activity, ["messages"] = Messages, ["folder"] = Folder, ["trash"] = dc => Trash(dc, false),
        ["trash-full"] = dc => Trash(dc, true), ["maps"] = Maps, ["preview"] = Preview, ["generic"] = Generic, ["siri"] = SiriOrb, ["vision"] = Vision,
    };
    private static readonly Dictionary<string, ImageSource> Cache = [];

    public static IEnumerable<string> Names => Art.Keys.Append("calendar");

    public static ImageSource Get(string name)
    {
        if (name == "calendar") return Draw(Calendar); // tarih değişir, önbelleğe alınmaz
        if (Cache.TryGetValue(name, out var i)) return i;
        return Cache[name] = Draw(Art[name]);
    }

    /// <summary>Tüm ikonları PNG olarak yazar (özel ikon hazırlamak isteyenlere şablon; uygulama simgesi de buradan üretilir).</summary>
    public static void Export(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var n in Names)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen()) dc.DrawImage(Get(n), new Rect(0, 0, 512, 512));
            var b = new System.Windows.Media.Imaging.RenderTargetBitmap(512, 512, 96, 96, PixelFormats.Pbgra32);
            b.Render(v);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(b) } };
            using var f = File.Create(Path.Combine(dir, n + ".png"));
            png.Save(f);
        }
    }

    public static ImageSource Draw(Action<DrawingContext> paint)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 100, 100)); // sabit sınır
            paint(dc);
        }
        var img = new DrawingImage(g);
        img.Freeze();
        return img;
    }

    /// <summary>Uygulamanın kendi ikonunu squircle içine yerleştirir.</summary>
    /// <param name="box">İkonun saydam olmayan bölgesi (0-1).</param>
    public static ImageSource Plate(ImageSource icon, Rect box, bool fullBleed, bool darkPlate) => Draw(dc =>
    {
        if (!fullBleed) Body(dc, darkPlate ? V(0xFF3A3D44, 0xFF17181B) : V(0xFFFFFFFF, 0xFFE4E6EA));
        // Dolu ikon gövdeyi kaplar; serbest biçimli ikon plakanın ortasına oturur
        var side = fullBleed ? 91.5 : 62;
        var scale = side / Math.Max(box.Width, box.Height);
        var r = new Rect(50 - (box.X + box.Width / 2) * scale, 50 - (box.Y + box.Height / 2) * scale, scale, scale);
        dc.PushClip(Squircle);
        dc.DrawImage(icon, r);
        dc.Pop();
        if (fullBleed) Rim(dc);
    });

    // ---- Yardımcılar ----

    private static Geometry MakeSquircle(double n, double size)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            const int steps = 180;
            var pts = new List<Point>();
            for (var i = 0; i <= steps; i++)
            {
                var a = 2 * Math.PI * i / steps;
                double cos = Math.Cos(a), sin = Math.Sin(a);
                pts.Add(new Point(50 + size / 2 * Math.Sign(cos) * Math.Pow(Math.Abs(cos), 2 / n), 50 + size / 2 * Math.Sign(sin) * Math.Pow(Math.Abs(sin), 2 / n)));
            }
            c.BeginFigure(pts[0], true, true);
            c.PolyLineTo(pts.Skip(1).ToList(), true, true);
        }
        g.Freeze();
        return g;
    }

    private static Brush F(uint c) => Theme.B(c);
    private static LinearGradientBrush V(uint a, uint b) => new(Theme.C(a), Theme.C(b), 90);
    private static Geometry P(string s) => Theme.Frozen(s);
    private static Pen S(uint c, double w) => new(F(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    private static void Body(DrawingContext dc, Brush fill)
    {
        // Yumuşak alt gölge, gövde ve kenar ışığı
        dc.PushTransform(new TranslateTransform(0, 1.1));
        dc.DrawGeometry(F(0x26000000), null, Squircle);
        dc.Pop();
        dc.DrawGeometry(fill, null, Squircle);
        Rim(dc);
    }

    private static void Rim(DrawingContext dc) =>
        dc.DrawGeometry(null, Edge, Inner);

    /// <summary>Liquid Glass kenarı: sol üstte ve sağ altta parlayan ince ışık.</summary>
    private static readonly Geometry Inner = MakeSquircle(5, 88.8);
    private static readonly Pen Edge = new(new LinearGradientBrush
    {
        StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
        GradientStops = { new(Theme.C(0xD9FFFFFF), 0), new(Theme.C(0x2EFFFFFF), .32), new(Theme.C(0x1FFFFFFF), .7), new(Theme.C(0x8CFFFFFF), 1) },
    }, 1.2);

    private static void Clipped(DrawingContext dc, Action a) { dc.PushClip(Squircle); a(); dc.Pop(); }

    private static void Rotated(DrawingContext dc, double angle, Action a) { dc.PushTransform(new RotateTransform(angle, 50, 50)); a(); dc.Pop(); }

    private static void Text(DrawingContext dc, string s, double size, FontWeight w, uint color, double cx, double y)
    {
        var t = new FormattedText(s, CultureInfo.GetCultureInfo("tr-TR"), FlowDirection.LeftToRight, new Typeface(Theme.Font, FontStyles.Normal, w, FontStretches.Normal), size, F(color), 1);
        dc.DrawText(t, new Point(cx - t.Width / 2, y));
    }

    // ---- Çizimler ----

    private static void SiriOrb(DrawingContext dc)
    {
        Body(dc, V(0xFF2B2C33, 0xFF07070A));
        // Camsı küre: içinde üst üste binen renk bulutları
        dc.PushClip(new EllipseGeometry(new Point(50, 50), 30, 30));
        dc.DrawRectangle(F(0xFF101225), null, new Rect(0, 0, 100, 100));
        void Glow(uint c, double x, double y, double rx, double ry) => dc.DrawEllipse(new RadialGradientBrush(Theme.C(c), Theme.C(c & 0x00FFFFFF)), null, new Point(x, y), rx, ry);
        Glow(0xF24A6BFF, 36, 38, 30, 27);
        Glow(0xE6FF4F9A, 66, 60, 29, 25);
        Glow(0xD92FE0E6, 38, 68, 25, 20);
        Glow(0xC7B66BFF, 62, 34, 24, 20);
        dc.DrawGeometry(null, S(0xF2FFFFFF, 3.4), P("M20,52 C33,40 43,44 50,51 S68,60 80,47"));
        dc.Pop();
        dc.DrawEllipse(null, new Pen(new LinearGradientBrush(Theme.C(0xE6FFFFFF), Theme.C(0x40FFFFFF), 65), 1.6), new Point(50, 50), 30, 30);
    }

    private static void Vision(DrawingContext dc)
    {
        Body(dc, V(0xFFFFFFFF, 0xFFE2E6F0));
        var edge = new Pen(new LinearGradientBrush(Theme.C(0xFF3C6BFF), Theme.C(0xFFFF4F8A), 45), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawGeometry(null, edge, P("M24,38 V31 A7,7 0 0 1 31,24 H38 M62,24 H69 A7,7 0 0 1 76,31 V38 M76,62 V69 A7,7 0 0 1 69,76 H62 M38,76 H31 A7,7 0 0 1 24,69 V62"));
        dc.DrawGeometry(edge.Brush, null, P("M50,31 L55,45 L69,50 L55,55 L50,69 L45,55 L31,50 L45,45 Z"));
    }

    private static void Finder(DrawingContext dc)
    {
        Body(dc, V(0xFF27B4FB, 0xFF0B63E8));
        Clipped(dc, () =>
        {
            // Sağ yarı: açık yüz; sınır çizgisi burnu oluşturan profil
            dc.DrawGeometry(V(0xFFF7FBFF, 0xFFC9E0F8), null, P("M57,0 C50,16 46.5,34 45.5,55 L54.5,55 C54.5,70 56,86 60,100 L100,100 L100,0 Z"));
            dc.DrawGeometry(null, S(0xFF12315E, 3), P("M57,4 C50,18 46.5,35 45.5,55 L54.5,55 C54.5,70 56,84 59,96"));
        });
        dc.DrawGeometry(null, S(0xFF12315E, 4.4), P("M31,32 V41 M69,32 V41"));
        dc.DrawGeometry(null, S(0xFF12315E, 3.6), P("M23,64 C36,78.5 64,78.5 77,64"));
        Rim(dc);
    }

    private static void Launchpad(DrawingContext dc)
    {
        Body(dc, V(0xFFFAFBFC, 0xFFD3D7DD));
        uint[] a = [0xFFFF6B5E, 0xFFFFB340, 0xFF5BD769, 0xFF32C5F4, 0xFF4C8DFF, 0xFF9B6BFF, 0xFFFF6FAE, 0xFF7A8290, 0xFFFFD43B];
        uint[] b = [0xFFE23A2E, 0xFFF58A07, 0xFF28A745, 0xFF0A93D6, 0xFF1C57E0, 0xFF6A35DB, 0xFFE0307F, 0xFF4B515C, 0xFFF0A800];
        for (var i = 0; i < 9; i++)
            dc.DrawRoundedRectangle(V(a[i], b[i]), null, new Rect(20.5 + i % 3 * 21.2, 20.5 + i / 3 * 21.2, 16.6, 16.6), 4.4, 4.4);
    }

    private static void Browser(DrawingContext dc)
    {
        Body(dc, V(0xFFFFFFFF, 0xFFE3E6EB));
        dc.DrawEllipse(V(0xFF21C3FB, 0xFF1A5FEA), null, new Point(50, 50), 38, 38);
        for (var i = 0; i < 72; i++)
            Rotated(dc, i * 5, () => dc.DrawLine(new Pen(F(0xD9FFFFFF), i % 6 == 0 ? .95 : .6), new Point(50, 14.6), new Point(50, i % 6 == 0 ? 20.4 : 18)));
        Rotated(dc, 45, () =>
        {
            dc.DrawGeometry(F(0x30000000), null, P("M45,51.5 L51.4,20.5 L57.8,51.5 L51.4,82.5 Z"));
            dc.DrawGeometry(F(0xFFFF4B3E), null, P("M44,50 L50,18.5 L56,50 Z"));
            dc.DrawGeometry(F(0xFFD42A20), null, P("M50,50 L50,18.5 L56,50 Z"));
            dc.DrawGeometry(F(0xFFFFFFFF), null, P("M44,50 L50,81.5 L56,50 Z"));
            dc.DrawGeometry(F(0xFFD8DCE2), null, P("M50,50 L50,81.5 L56,50 Z"));
        });
    }

    private static void Settings(DrawingContext dc)
    {
        Body(dc, V(0xFFE6E8EB, 0xFFA5A9B0));
        void Gear(double r, double tooth, int n, Brush b, double hole)
        {
            var g = new GeometryGroup { FillRule = FillRule.Nonzero };
            g.Children.Add(new EllipseGeometry(new Point(50, 50), r, r));
            for (var i = 0; i < n; i++)
                g.Children.Add(new RectangleGeometry(new Rect(50 - tooth / 2, 50 - r - 3.6, tooth, 8), 1.1, 1.1, new RotateTransform(360.0 / n * i, 50, 50)));
            dc.DrawGeometry(b, null, new CombinedGeometry(GeometryCombineMode.Exclude, g, new EllipseGeometry(new Point(50, 50), hole, hole)));
        }
        dc.DrawEllipse(V(0xFF6A6E76, 0xFF3C3F45), null, new Point(50, 50), 38.5, 38.5);
        Gear(31.5, 3.6, 36, V(0xFFF1F2F4, 0xFFB9BDC4), 24.5);
        dc.DrawEllipse(V(0xFF4A4D54, 0xFF2D2F34), null, new Point(50, 50), 24.5, 24.5);
        for (var i = 0; i < 3; i++)
            Rotated(dc, i * 120, () => dc.DrawGeometry(V(0xFFE9EBEE, 0xFFC0C4CA), null, P("M47.2,48 L48,23 H52 L52.8,48 Z")));
        Gear(12, 3.2, 16, V(0xFFF4F5F7, 0xFFB4B8BF), 5);
    }

    private static void Notes(DrawingContext dc)
    {
        Body(dc, V(0xFFFFFFFF, 0xFFF0F1F3));
        Clipped(dc, () =>
        {
            dc.DrawRectangle(V(0xFFFFDC4E, 0xFFFBB904), null, new Rect(0, 0, 100, 29));
            dc.DrawRectangle(F(0x22000000), null, new Rect(0, 29, 100, .9));
            for (var i = 0; i < 13; i++) dc.DrawEllipse(F(0xFFC9CCD1), null, new Point(9 + i * 7, 34.5), 1, 1);
            for (var i = 0; i < 4; i++) dc.DrawRectangle(F(0xFFD5D8DD), null, new Rect(16, 47 + i * 11.5, i == 3 ? 40 : 68, 1.7));
        });
        Rim(dc);
    }

    private static void Calendar(DrawingContext dc)
    {
        var now = DateTime.Now;
        Body(dc, V(0xFFFFFFFF, 0xFFF1F2F4));
        Text(dc, now.ToString("MMM", CultureInfo.GetCultureInfo("tr-TR")).ToUpper(CultureInfo.GetCultureInfo("tr-TR")), 15, FontWeights.SemiBold, 0xFFFF3B30, 50, 14);
        Text(dc, now.Day.ToString(), 50, FontWeights.Medium, 0xFF1D1D1F, 50, 27);
    }

    private static void Mail(DrawingContext dc)
    {
        Body(dc, V(0xFF3FD0FD, 0xFF1763EE));
        dc.DrawRoundedRectangle(V(0xFFFFFFFF, 0xFFE6EEF9), null, new Rect(18, 29, 64, 43), 6, 6);
        dc.DrawGeometry(null, S(0xFF9DB9DD, 2), P("M21,69 L42,50 M79,69 L58,50"));
        dc.DrawGeometry(F(0xFFFFFFFF), S(0xFF8CADD8, 2.2), P("M20.5,32.5 L45,53.5 Q50,57.5 55,53.5 L79.5,32.5"));
    }

    private static void Photos(DrawingContext dc)
    {
        Body(dc, V(0xFFFFFFFF, 0xFFEFF0F3));
        uint[] c = [0xCCF7A21B, 0xCCF6D41F, 0xCC9CCB3B, 0xCC3FB68B, 0xCC3C9BE0, 0xCC5B6FD6, 0xCCA45BC8, 0xCCEB5757];
        for (var i = 0; i < 8; i++)
        {
            var k = i;
            Rotated(dc, i * 45, () => dc.DrawRoundedRectangle(F(c[k]), null, new Rect(41, 16, 18, 31), 9, 9));
        }
    }

    private static void Music(DrawingContext dc)
    {
        Body(dc, V(0xFFFD6480, 0xFFF5213F));
        dc.DrawGeometry(F(0xFFFFFFFF), null, P("M41,30 L72,23.5 V62 A9.2,8.2 -18 1 1 66,54.6 V38.5 L47,42.6 V69 A9.2,8.2 -18 1 1 41,61.4 Z"));
    }

    private static void Terminal(DrawingContext dc)
    {
        Body(dc, V(0xFF4A4D53, 0xFF15161A));
        dc.DrawGeometry(V(0xFF24262B, 0xFF0B0C0E), null, new CombinedGeometry(GeometryCombineMode.Intersect, Squircle, Squircle, new ScaleTransform(.93, .93, 50, 50)));
        dc.DrawGeometry(null, S(0xFFF4F5F7, 4.4), P("M23,30 L34,39.5 L23,49 M39,50 H54"));
    }

    private static void Calculator(DrawingContext dc)
    {
        Body(dc, V(0xFF55585E, 0xFF25272B));
        dc.DrawRoundedRectangle(F(0xFF101114), null, new Rect(19, 17, 62, 17), 4, 4);
        Text(dc, "123", 12.5, FontWeights.Medium, 0xFFFFFFFF, 67, 17.6);
        for (var y = 0; y < 3; y++)
            for (var x = 0; x < 4; x++)
                dc.DrawEllipse(x == 3 ? V(0xFFFFB03A, 0xFFFB8500) : y == 0 ? F(0xFFB9BCC3) : F(0xFF7C8088), null, new Point(26.5 + x * 15.7, 45 + y * 15.2), 6, 6);
    }

    private static void Store(DrawingContext dc)
    {
        Body(dc, V(0xFF1CC6FB, 0xFF1C62F0));
        dc.DrawGeometry(null, S(0xFFFFFFFF, 6.4), P("M54.5,23.5 L31,64.2 M45.5,23.5 L69,64.2 M20.5,60 H56 M66.5,60 H79.5 M27.5,70.2 L25.8,73.2 M72.5,70.2 L74.2,73.2"));
    }

    private static void Clock(DrawingContext dc)
    {
        Body(dc, V(0xFF3A3C42, 0xFF0F1012));
        dc.DrawEllipse(F(0xFFFDFDFE), null, new Point(50, 50), 38, 38);
        for (var i = 0; i < 12; i++) Rotated(dc, i * 30, () => dc.DrawLine(S(0xFF26282C, i % 3 == 0 ? 2.6 : 1.5), new Point(50, 16.5), new Point(50, 21)));
        dc.DrawLine(S(0xFF1B1C1F, 4), new Point(50, 50), new Point(33.5, 40));
        dc.DrawLine(S(0xFF1B1C1F, 3), new Point(50, 50), new Point(69, 32));
        dc.DrawLine(S(0xFFFF9500, 1.4), new Point(46, 42), new Point(63, 76));
        dc.DrawEllipse(F(0xFFFF9500), null, new Point(50, 50), 2.8, 2.8);
    }

    private static void Camera(DrawingContext dc)
    {
        Body(dc, V(0xFFE9EBEE, 0xFFB2B6BD));
        dc.DrawGeometry(V(0xFF4B4E55, 0xFF1F2125), null, P("M37,28 L41,21.5 Q42.5,20 45,20 H55 Q57.5,20 59,21.5 L63,28 H77 Q83,28 83,34 V68 Q83,74 77,74 H23 Q17,74 17,68 V34 Q17,28 23,28 Z"));
        dc.DrawEllipse(F(0xFFD6D9DE), null, new Point(50, 50), 17.5, 17.5);
        dc.DrawEllipse(new RadialGradientBrush(Theme.C(0xFF5E7FC8), Theme.C(0xFF0A0F22)), null, new Point(50, 50), 14, 14);
        dc.DrawEllipse(F(0x99FFFFFF), null, new Point(45, 45), 3.4, 3.4);
        dc.DrawEllipse(F(0xFFFFCC00), null, new Point(74.5, 36), 2.5, 2.5);
    }

    private static void Activity(DrawingContext dc)
    {
        Body(dc, V(0xFFF7F8FA, 0xFFC9CDD4));
        dc.DrawRoundedRectangle(V(0xFF2B2E34, 0xFF0D0E10), null, new Rect(14.5, 17, 71, 66), 11, 11);
        for (var i = 1; i < 4; i++) dc.DrawLine(new Pen(F(0x2256F07A), .7), new Point(15, 17 + i * 16.5), new Point(85, 17 + i * 16.5));
        dc.DrawGeometry(null, S(0xFF45E56B, 3), P("M16.5,52 H31 L36,41 L42.5,68 L50,28 L57,60 L61.5,49 L64.5,52 H83.5"));
    }

    private static void Messages(DrawingContext dc)
    {
        Body(dc, V(0xFF67F27C, 0xFF10B93A));
        dc.DrawGeometry(V(0xFFFFFFFF, 0xFFEAF7ED), null, P("M50,23 C69.5,23 84,34 84,48.5 C84,63 69.5,74 50,74 C46,74 42.3,73.6 38.8,72.7 C35,76.5 29.6,79.2 23.6,79.4 C27.2,76 29,72.2 28.8,68.4 C20.8,64 16,57 16,48.5 C16,34 30.5,23 50,23 Z"));
    }

    private static void Maps(DrawingContext dc)
    {
        Body(dc, V(0xFFE9F3DE, 0xFFCFE6C2));
        Clipped(dc, () =>
        {
            dc.DrawGeometry(F(0xFF8FCBF5), null, P("M0,70 C25,58 38,84 62,74 S88,60 100,66 V100 H0 Z"));
            dc.DrawGeometry(null, S(0xFFFFFFFF, 11), P("M-4,32 L104,56 M36,-4 L58,104"));
            dc.DrawGeometry(null, S(0xFFFFC83D, 6.5), P("M-4,32 L104,56"));
        });
        dc.DrawGeometry(V(0xFFFF6A5C, 0xFFE0281B), null, P("M62,16 A16,16 0 0 1 78,32 C78,44 62,59 62,59 C62,59 46,44 46,32 A16,16 0 0 1 62,16 Z"));
        dc.DrawEllipse(F(0xFFFFFFFF), null, new Point(62, 32), 6, 6);
        Rim(dc);
    }

    private static void Preview(DrawingContext dc)
    {
        Body(dc, V(0xFFFFFFFF, 0xFFE2E5EA));
        dc.DrawRoundedRectangle(V(0xFF7CC8FA, 0xFFD6EEFC), null, new Rect(16, 18, 60, 48), 5, 5);
        dc.PushClip(new RectangleGeometry(new Rect(16, 18, 60, 48), 5, 5));
        dc.DrawEllipse(F(0xFFFFD75A), null, new Point(62, 31), 6.5, 6.5);
        dc.DrawGeometry(F(0xFF3E9A5B), null, P("M10,70 L32,41 L47,58 L57,48 L82,70 Z"));
        dc.Pop();
        dc.DrawLine(S(0xFF4A4E56, 7), new Point(74, 76), new Point(83, 85));
        dc.DrawEllipse(F(0x66FFFFFF), S(0xFF5D626B, 4.4), new Point(63, 64), 15, 15);
    }

    private static void Folder(DrawingContext dc)
    {
        dc.DrawGeometry(V(0xFF4FB4EE, 0xFF2D8FD6), null, P("M8,26 Q8,19 15,19 H36 Q39,19 41,21 L46,26 H85 Q92,26 92,33 V74 Q92,81 85,81 H15 Q8,81 8,74 Z"));
        dc.DrawGeometry(V(0xFF8FD6FB, 0xFF4BAEEB), null, P("M8,39 Q8,34 13,34 H87 Q92,34 92,39 V75 Q92,82 85,82 H15 Q8,82 8,75 Z"));
        dc.DrawGeometry(null, S(0xB32A7FBF, 4), P("M50,45 V68 M40.5,59 L50,68.5 L59.5,59"));
    }

    private static void Trash(DrawingContext dc, bool full)
    {
        if (full)
        {
            // Buruşuk kâğıtlar ağızdan taşar
            dc.DrawGeometry(V(0xFFFFFFFF, 0xFFD6D9DE), S(0x33000000, .6), P("M24,24 L31,9 L44,13 L49,5 L60,12 L70,8 L77,24 Z"));
            dc.DrawGeometry(null, S(0x40000000, .9), P("M31,9 L38,22 M44,13 L50,22 L60,12 M70,8 L66,22"));
        }
        const string can = "M18.5,21 H81.5 L74.5,87 Q74,93 68,93 H32 Q26,93 25.5,87 Z";
        dc.DrawGeometry(new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0), GradientStops = { new(Theme.C(0xE6C9CDD4), 0), new(Theme.C(0xD9F6F7F9), .28), new(Theme.C(0xCCE2E5EA), .62), new(Theme.C(0xE6AEB3BB), 1) } }, S(0x40596070, .8), P(can));
        dc.PushClip(P(can));
        for (var i = 0; i < 11; i++)
        {
            var x = 21 + i * 5.8;
            dc.DrawLine(new Pen(F(0x4D5C6370), 1.1), new Point(x, 24), new Point(50 + (x - 50) * .8, 93));
        }
        for (var i = 0; i < 6; i++) dc.DrawLine(new Pen(F(0x2E5C6370), .9), new Point(15, 34 + i * 10), new Point(85, 34 + i * 10));
        dc.Pop();
        dc.DrawEllipse(full ? null : V(0xFF70767F, 0xFFA7ACB5), new Pen(V(0xFFFFFFFF, 0xFFA3A8B0), 2.6), new Point(50, 21), 31.5, 5.2);
    }

    private static void Generic(DrawingContext dc)
    {
        Body(dc, V(0xFFFFFFFF, 0xFFDDE0E5));
        dc.DrawGeometry(null, S(0xFF8A9099, 3), P("M50,24 L73,37 V63 L50,76 L27,63 V37 Z M27,37 L50,50 L73,37 M50,50 V76"));
    }
}
