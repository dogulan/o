using Xunit;
using MacMode.Core;

public class CaptionScanTests
{
    /// <summary>Sağdan başlayan düğmeler: (genişlik, kod). Yükseklik h, üstte 'top' piksel boyutlandırma kenarı.</summary>
    private static Func<int, int, int> Window(int width, int h, int top, params (int W, int Code)[] fromRight) => (x, y) =>
    {
        if (y < top) return 12; // HTTOP
        if (y >= h) return 1;
        var right = width;
        foreach (var (w, code) in fromRight)
        {
            if (x < right && x >= right - w) return code;
            right -= w;
        }
        return 2;
    };

    [Theory]
    [InlineData(1.0, 46, 41)] // Chrome
    [InlineData(1.0, 47, 32)] // standart
    [InlineData(1.5, 69, 48)]
    [InlineData(2.5, 115, 100)] // yüksek DPI
    public void FindsAllThreeButtonsExactly(double scale, int w, int h) =>
        Assert.Equal(new CaptionButtons(3 * w, h), CaptionScan.Find(Window(1800, h, (int)(4 * scale), (w, 20), (w, 9), (w, 8)), 1800, scale));

    [Fact]
    public void CloseOnlyDialog() => Assert.Equal(new CaptionButtons(46, 32), CaptionScan.Find(Window(400, 32, 4, (46, 20)), 400, 1));

    [Fact]
    public void InfersTheRestWhenOnlyMaximizeAnswers() => // kapat ve küçült "istemci alanı" diyor
        Assert.Equal(new CaptionButtons(138, 36), CaptionScan.Find(Window(1200, 36, 0, (46, 1), (46, 9), (46, 1)), 1200, 1));

    [Fact]
    public void NothingWithoutButtons()
    {
        Assert.Null(CaptionScan.Find((_, _) => 1, 1200, 1));
        Assert.Null(CaptionScan.Find((_, _) => CaptionScan.Failed, 1200, 1));
        Assert.Null(CaptionScan.Find(Window(1200, 40, 0, (300, 2), (46, 9)), 1200, 1)); // sağ köşede değil
    }
}

public class MotionTests
{
    private static readonly Box From = new(300, 100, 800, 500), To = new(900, 1000, 50, 50);

    [Fact]
    public void GenieStartsAsTheWindowAndEndsInTheIcon()
    {
        foreach (var f in new Func<double, double, Box, Box, (double, double, double)>[] { Motion.Genie, Motion.Scale })
        {
            Assert.Equal((300, 1100, 100), f(0, 0, From, To));
            Assert.Equal((300, 1100, 600), f(0, 1, From, To));
            var (l, r, y) = f(1, 0, From, To);
            Assert.InRange(y, 999.9, 1000.1);
            Assert.InRange(l, 899, 901);
            Assert.InRange(r, 949, 951);
        }
    }

    [Fact]
    public void GenieNeverFoldsOver()
    {
        for (var p = 0.0; p <= 1; p += .05)
        {
            var last = double.NegativeInfinity;
            for (var v = 0.0; v <= 1.001; v += .05)
            {
                var (l, r, y) = Motion.Genie(p, Math.Min(1, v), From, To);
                Assert.True(r > l && y >= last - 1e-9);
                Assert.InRange(l, 299, 901);
                last = y;
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(13)]
    [InlineData(40)]
    public void SpreadFitsWithoutOverlap(int n)
    {
        var rnd = new Random(n);
        var windows = Enumerable.Range(0, n).Select(_ => new Box(rnd.Next(1500), rnd.Next(800), rnd.Next(200, 1900), rnd.Next(150, 1000))).ToList();
        var area = new Box(40, 60, 1840, 900);
        var r = Motion.Spread(windows, area, 30);
        Assert.Equal(n, r.Count);
        for (var i = 0; i < n; i++)
        {
            Assert.True(r[i].X >= area.X - .1 && r[i].Y >= area.Y - .1 && r[i].Right <= area.Right + .1 && r[i].Bottom <= area.Bottom + .1);
            Assert.Equal(windows[i].W / windows[i].H, r[i].W / r[i].H, 3);
            for (var j = 0; j < i; j++)
                Assert.False(r[i].X < r[j].Right && r[j].X < r[i].Right && r[i].Y < r[j].Bottom && r[j].Y < r[i].Bottom);
        }
        Assert.Empty(Motion.Spread([], area, 30));
    }
}

public class HardwareNameTests
{
    [Theory]
    [InlineData("Dell Inc.", "XPS 15 9530", "Dell XPS 15 9530")]
    [InlineData("ASUSTeK COMPUTER INC.", "ROG Strix", "ASUSTeK ROG Strix")]
    [InlineData("Micro-Star International Co., Ltd.", "MS-7C56", "Micro-Star International MS-7C56")]
    [InlineData("HP", "HP Spectre x360", "HP Spectre x360")]
    [InlineData("", "Bilgisayar", "Bilgisayar")]
    [InlineData("Incantation", "One", "Incantation One")]
    public void Reads(string maker, string model, string name) => Assert.Equal(name, HardwareName.Join(maker, model));
}
