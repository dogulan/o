using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MacMode.Core;

namespace MacMode.UI;

/// <summary>
/// Sıfırdan çizilmiş macOS tarzı imleç seti (32 birimlik ızgara). İstenen boyutta vektörden üretilir,
/// bu yüzden %150-%200 ölçekte de keskindir.
/// </summary>
internal static class CursorArt
{
    private const double Edge = 1.15;

    public sealed record Shape(uint[] Ids, Point Hot, Action<DrawingContext, double> Paint, int Frames = 1);

    /// <summary>Çizim renkleri: gövde ve kenar.</summary>
    private static Brush _core = Brushes.White, _edge = Brushes.Black;

    private static readonly Geometry ArrowShape = G("M3,2.5 V20.6 L7.3,16.5 L10.05,23 L13,21.75 L10.3,15.4 H16.2 Z");
    private static readonly Geometry Beam = G("M12.4,6 C14.2,6 15.3,6.4 16,7.3 C16.7,6.4 17.8,6 19.6,6 V7.4 C17.6,7.4 16.75,8 16.75,9.4 V15.3 H18.2 V16.7 H16.75 V22.6 C16.75,24 17.6,24.6 19.6,24.6 V26 C17.8,26 16.7,25.6 16,24.7 C15.3,25.6 14.2,26 12.4,26 V24.6 C14.4,24.6 15.25,24 15.25,22.6 V16.7 H13.8 V15.3 H15.25 V9.4 C15.25,8 14.4,7.4 12.4,7.4 Z");
    private static readonly Geometry Cross = G("M15.3,6 H16.7 V15.3 H26 V16.7 H16.7 V26 H15.3 V16.7 H6 V15.3 H15.3 Z");
    private static readonly Geometry DoubleArrow = G("M4.5,16 L10.4,10.6 V14.6 H21.6 V10.6 L27.5,16 L21.6,21.4 V17.4 H10.4 V21.4 Z");
    private static readonly Geometry Move = G("M16,4 L20.2,8.8 H17.3 V14.7 H23.2 V11.8 L28,16 L23.2,20.2 V17.3 H17.3 V23.2 H20.2 L16,28 L11.8,23.2 H14.7 V17.3 H8.8 V20.2 L4,16 L8.8,11.8 V14.7 H14.7 V8.8 H11.8 Z");
    private static readonly Geometry Hand = MakeHand();
    private static readonly Geometry HandLines = G("M15,17 V21.6 M18.3,17.4 V21.6 M21.4,18 V21.6");

    // OCR_* sistem imleç kimlikleri
    public static readonly Shape[] All =
    [
        new([32512], new(3, 2.5), (dc, _) => Arrow(dc)),
        new([32513], new(16, 16), (dc, _) => Body(dc, Beam)),
        new([32514], new(16, 16), (dc, t) => Ball(dc, 16, 16, 8.6, t), 24),
        new([32515], new(16, 16), (dc, _) => Body(dc, Cross)),
        new([32516], new(16, 5), (dc, _) => Body(dc, G("M16,4.5 L21,11 H17.4 V27 H14.6 V11 H11 Z"))),
        new([32642], new(16, 16), (dc, _) => Body(dc, Turned(DoubleArrow, 45))),
        new([32643], new(16, 16), (dc, _) => Body(dc, Turned(DoubleArrow, -45))),
        new([32644], new(16, 16), (dc, _) => Body(dc, DoubleArrow)),
        new([32645], new(16, 16), (dc, _) => Body(dc, Turned(DoubleArrow, 90))),
        new([32646], new(16, 16), (dc, _) => Body(dc, Move)),
        new([32648], new(3, 2.5), (dc, _) => { Arrow(dc); Forbidden(dc); }),
        new([32649], new(13.2, 4), (dc, _) => { Body(dc, Hand); dc.DrawGeometry(null, Pen(_edge, .9), HandLines); }),
        new([32650], new(3, 2.5), (dc, t) => { Arrow(dc); Ball(dc, 22.5, 22.5, 6, t); }, 24),
        new([32651], new(3, 2.5), (dc, _) => { Arrow(dc); Question(dc); }),
    ];

    private static Geometry G(string d) { var g = Geometry.Parse(d); g.Freeze(); return g; }
    private static Pen Pen(Brush b, double w) => new(b, w) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    private static Geometry Turned(Geometry g, double angle)
    {
        var c = g.Clone();
        c.Transform = new RotateTransform(angle, 16, 16);
        return c;
    }

    /// <summary>İşaret eden el: parmaklar + başparmak + avuç birleşimi.</summary>
    private static Geometry MakeHand()
    {
        Geometry Finger(double x, double top, double bottom, double w) => new RectangleGeometry(new Rect(x, top, w, bottom - top), w / 2, w / 2);
        var thumb = new RectangleGeometry(new Rect(6.6, 14.6, 3.6, 9.4), 1.8, 1.8) { Transform = new RotateTransform(-34, 8.4, 19.3) };
        var palm = new RectangleGeometry(new Rect(10, 15.4, 14, 11.6), 4.6, 4.6);
        Geometry all = palm;
        foreach (var g in new[] { Finger(11.6, 3.4, 20, 3.3), Finger(14.9, 10.6, 22, 3.3), Finger(18.1, 11.4, 22, 3.2), Finger(21, 12.6, 23, 3), thumb })
            all = Geometry.Combine(all, g, GeometryCombineMode.Union, null);
        all.Freeze();
        return all;
    }

    private static void Body(DrawingContext dc, Geometry g)
    {
        dc.DrawGeometry(_edge, Pen(_edge, Edge * 2), g);
        dc.DrawGeometry(_core, null, g);
    }

    private static void Arrow(DrawingContext dc) => Body(dc, ArrowShape);

    /// <summary>Dönen renkli bekleme topu.</summary>
    private static void Ball(DrawingContext dc, double cx, double cy, double r, double turn)
    {
        uint[] colors = [0xFFFF453A, 0xFFFF9F0A, 0xFFFFD60A, 0xFF32D74B, 0xFF0A84FF, 0xFFBF5AF2];
        dc.DrawEllipse(Theme.B(0x40000000), null, new Point(cx, cy + .5), r + .9, r + .9);
        dc.PushClip(new EllipseGeometry(new Point(cx, cy), r, r));
        for (var i = 0; i < 6; i++)
        {
            // Kıvrımlı dilimler: merkeze yaklaştıkça açı kayar
            var a = (i / 6.0 + turn) * 2 * Math.PI;
            var f = new StreamGeometry();
            using (var c = f.Open())
            {
                Point P(double ang, double rad) => new(cx + Math.Cos(ang) * rad, cy + Math.Sin(ang) * rad);
                c.BeginFigure(new Point(cx, cy), true, true);
                c.QuadraticBezierTo(P(a - .55, r * .55), P(a, r + 1), true, true);
                c.LineTo(P(a + Math.PI / 6, r + 2.2), true, true);
                c.LineTo(P(a + Math.PI / 3 + .03, r + 1), true, true);
                c.QuadraticBezierTo(P(a + Math.PI / 3 - .52, r * .55), new Point(cx, cy), true, true);
            }
            dc.DrawGeometry(Theme.B(colors[i]), null, f);
        }
        dc.DrawEllipse(new LinearGradientBrush(Theme.C(0x8CFFFFFF), Theme.C(0x05FFFFFF), 90), null, new Point(cx, cy - r * .42), r * .72, r * .5);
        dc.Pop();
    }

    private static void Forbidden(DrawingContext dc)
    {
        var c = new Point(22, 23);
        dc.DrawEllipse(Brushes.White, Pen(Brushes.White, 2.2), c, 5.2, 5.2);
        dc.DrawEllipse(null, new Pen(Theme.B(0xFFE5342B), 2), c, 4.6, 4.6);
        dc.DrawLine(new Pen(Theme.B(0xFFE5342B), 2), new Point(18.9, 19.9), new Point(25.1, 26.1));
    }

    private static void Question(DrawingContext dc)
    {
        dc.DrawEllipse(Theme.Accent, Pen(Brushes.White, 1.2), new Point(22, 23), 5.4, 5.4);
        dc.DrawGeometry(null, Pen(Brushes.White, 1.3), G("M20.3,21.6 A1.75,1.75 0 1 1 22.6,23.2 C22.1,23.4 22,23.7 22,24.2"));
        dc.DrawEllipse(Brushes.White, null, new Point(22, 26), .8, .8);
    }

    /// <summary>İmleci .cur (tek kare) ya da .ani (animasyonlu) dosya içeriği olarak üretir.</summary>
    public static byte[] Build(Shape s, int size, bool black)
    {
        (_core, _edge) = black ? (Brushes.Black, Brushes.White) : (Brushes.White, Brushes.Black);
        var k = size / 32.0;
        var frames = new List<byte[]>();
        for (var i = 0; i < s.Frames; i++)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen()) { dc.PushTransform(new ScaleTransform(k, k)); s.Paint(dc, i / (double)s.Frames); }
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(v);
            var px = new byte[size * size * 4];
            new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0).CopyPixels(px, size * 4, 0);
            frames.Add(CursorFile.BuildCur(px, size, (int)Math.Round(s.Hot.X * k), (int)Math.Round(s.Hot.Y * k)));
        }
        return frames.Count == 1 ? frames[0] : CursorFile.BuildAni(frames, 3);
    }
}
