using System.Globalization;
using MacMode.Core;
using Xunit;

public class CalculatorTests
{
    [Theory]
    [InlineData("2+2", 4)]
    [InlineData("2 + 3 * 4", 14)]
    [InlineData("(2+3)*4", 20)]
    [InlineData("3,5*2", 7)]
    [InlineData("3.5*2", 7)]
    [InlineData("1.234,5+0", 1234.5)]
    [InlineData("1,234.5+0", 1234.5)]
    [InlineData("1.000.000/4", 250000)]
    [InlineData("-5+3", -2)]
    [InlineData("-2^2", -4)]
    [InlineData("2^-1", 0.5)]
    [InlineData("2^3^2", 512)]
    [InlineData("200+15%", 230)]
    [InlineData("200-10%", 180)]
    [InlineData("200*15%", 30)]
    [InlineData("sqrt(16)+1", 5)]
    [InlineData("√9", 3)]
    [InlineData("10÷4×2", 5)]
    [InlineData("log(1000)", 3)]
    public void Evaluates(string expr, double expected)
    {
        Assert.True(Calculator.TryEvaluate(expr, out var v));
        Assert.Equal(expected, v, 9);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2024")]
    [InlineData("chrome")]
    [InlineData("e")]
    [InlineData("2+")]
    [InlineData("(2+3")]
    [InlineData("1/0")]
    [InlineData("2 3+1")]
    [InlineData("c++")]
    [InlineData("sin")]
    public void RejectsNonExpressions(string expr) => Assert.False(Calculator.TryEvaluate(expr, out _));

    [Fact]
    public void DeepNestingDoesNotOverflowStack()
    {
        Assert.False(Calculator.TryEvaluate(new string('(', 199), out _));
        Assert.False(Calculator.TryEvaluate(new string('-', 199), out _));
        Assert.False(Calculator.TryEvaluate(new string('√', 199), out _));
    }

    [Fact]
    public void FormatsWithoutBinaryNoise()
    {
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        Assert.Equal("0,3", Calculator.Format(0.1 + 0.2, tr));
        Assert.Equal("1.234.567,5", Calculator.Format(1234567.5, tr));
        Assert.Equal("0", Calculator.Format(0, tr));
        Assert.Equal("-2", Calculator.Format(-2, tr));
    }
}

public class SearchRankerTests
{
    private static int S(string q, string c) => SearchRanker.Score(SearchRanker.Fold(q), SearchRanker.Fold(c));

    [Fact]
    public void OrdersMatchesSensibly()
    {
        Assert.True(S("not", "Not Defteri") > S("not", "Sticky Notes"));
        Assert.True(S("code", "Code") > S("code", "Visual Studio Code"));
        Assert.True(S("code", "Visual Studio Code") > S("code", "Unicode Map"));
        Assert.True(S("vsc", "Visual Studio Code") > 0);
        Assert.Equal(0, S("xyz", "Visual Studio Code"));
        Assert.Equal(0, S("", "Chrome"));
    }

    [Theory]
    [InlineData("gorev", "Görev Yöneticisi")]
    [InlineData("GÖREV", "Görev Yöneticisi")]
    [InlineData("isik", "Gece Işığı Isik")]
    [InlineData("İstanbul", "istanbul fotoğrafları")]
    public void IgnoresTurkishDiacritics(string q, string c) => Assert.True(S(q, c) > 0);
}

public class DockMathTests
{
    private static (double[] L, double[] W) Run(double mouse, double k = 1, double m = 1.8)
    {
        var w = Enumerable.Repeat(60.0, 12).ToArray();
        double[] l = new double[12], z = new double[12];
        DockMath.Layout(w, mouse, m, 180, k, l, z);
        return (l, z);
    }

    [Fact]
    public void IconsAlwaysTileWithoutGapsOrOverlap()
    {
        for (double mouse = -50; mouse <= 770; mouse += 7)
        {
            var (l, w) = Run(mouse);
            for (var i = 1; i < l.Length; i++) Assert.Equal(l[i - 1] + w[i - 1], l[i], 6);
            Assert.All(w, x => Assert.InRange(x, 60 - 1e-9, 60 * 1.8 + 1e-9));
        }
    }

    [Fact]
    public void PointUnderCursorStaysPut()
    {
        var (l, w) = Run(330); // 5. ikonun tam ortası
        Assert.Equal(330, l[5] + w[5] / 2, 6);
        Assert.Equal(w.Max(), w[5]);
    }

    [Fact]
    public void ZeroIntensityIsIdentity()
    {
        var (l, w) = Run(200, k: 0);
        for (var i = 0; i < l.Length; i++) { Assert.Equal(i * 60, l[i], 9); Assert.Equal(60, w[i], 9); }
    }

    [Fact]
    public void OverflowStaysWithinReservedMargin()
    {
        var max = DockMath.MaxOverflow(1.8, 180) + 1e-6;
        for (double mouse = 0; mouse <= 720; mouse += 5)
        {
            var (l, w) = Run(mouse);
            Assert.True(l[0] >= -max && l[^1] + w[^1] <= 720 + max);
        }
    }
}

public class CursorFileTests
{
    [Fact]
    public void CurHeaderIsValid()
    {
        var cur = CursorFile.BuildCur(new byte[48 * 48 * 4], 48, 3, 4);
        Assert.Equal(2, BitConverter.ToInt16(cur, 2));
        Assert.Equal(48, cur[6]);
        Assert.Equal(3, BitConverter.ToInt16(cur, 10));
        Assert.Equal(cur.Length - 22, BitConverter.ToInt32(cur, 14));
        Assert.Equal(96, BitConverter.ToInt32(cur, 30));
    }

    [Fact]
    public void AniChunkSizesAddUp()
    {
        var f = CursorFile.BuildCur(new byte[32 * 32 * 4], 32, 16, 16);
        var ani = CursorFile.BuildAni([f, f, f], 3);
        Assert.Equal(ani.Length - 8, BitConverter.ToInt32(ani, 4));
        Assert.Equal(3, BitConverter.ToInt32(ani, 24));
    }
}

public class PersistenceTests
{
    [Fact]
    public void OldSettingsFileGetsNewFeatures()
    {
        // 1.0'dan kalan dosyada bu alanlar yoktur: yeni özellikler açık gelmeli, eskiler korunmalı
        var r = Settings.FromJson("""{"DockIconSize": 60}""");
        Assert.Equal(60, r.DockIconSize);
        Assert.Equal((MinimizeEffect.Genie, StartKey.Launchpad), (r.MinimizeEffect, r.StartKey));
        Assert.True(r.AppSwitcher && r.MissionControl && r.VolumeHud);
        var s = Settings.FromJson(new Settings { MinimizeEffect = MinimizeEffect.Windows, StartKey = StartKey.Spotlight, AppSwitcher = false }.ToJson());
        Assert.Equal((MinimizeEffect.Windows, StartKey.Spotlight, false), (s.MinimizeEffect, s.StartKey, s.AppSwitcher));
    }

    [Fact]
    public void SettingsRoundTripAndClamp()
    {
        var s = new Settings { DockIconSize = 64, Monitors = MonitorMode.Primary, DockPinned = ["finder", "Kişiler"] };
        var r = Settings.FromJson(s.ToJson());
        Assert.Equal(64, r.DockIconSize);
        Assert.Equal(MonitorMode.Primary, r.Monitors);
        Assert.Equal(["finder", "Kişiler"], r.DockPinned!);
        Assert.Equal(96, Settings.FromJson("""{"DockIconSize": 5000}""").DockIconSize);
    }

    [Fact]
    public void CorruptFilesNeverThrow()
    {
        var p = Path.GetTempFileName();
        File.WriteAllText(p, "{ bozuk");
        Assert.NotNull(Settings.Load(p));
        Assert.Null(SessionSnapshot.TryLoad(p));
        File.Delete(p);
        Assert.Null(SessionSnapshot.TryLoad(p));
    }

    [Fact]
    public void SnapshotRoundTrips()
    {
        var p = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "session.json");
        var s = new SessionSnapshot { TaskbarState = 1, Wallpaper = new() { Global = @"C:\ğ.jpg", PerMonitor = { ["m1"] = "a" } } };
        s.Registry.Add(new RegistryValue { Key = "K", Name = "", KeyExisted = true, Existed = true, Text = "x" });
        AtomicFile.Write(p, s.ToJson());
        var r = SessionSnapshot.TryLoad(p)!;
        Assert.Equal(1, r.TaskbarState);
        Assert.Equal(@"C:\ğ.jpg", r.Wallpaper!.Global);
        Assert.Equal("x", r.Registry.Single().Text);
        Directory.Delete(Path.GetDirectoryName(p)!, true);
    }
}

public class WindowMoveTests
{
    private static readonly int[] Before = [0, 0, 800, 600], After = [0, 28, 800, 628];

    [Fact]
    public void RestoresOnlyOurShift()
    {
        var w = new WindowMove(1, Before, After);
        Assert.True(w.ShouldRestore(After, 76));
        Assert.False(w.ShouldRestore([50, 90, 850, 690], 76));                     // kullanıcı taşımış
        Assert.False(new WindowMove(1, Before, [0, 300, 800, 900]).ShouldRestore([0, 300, 800, 900], 76)); // çok büyük kayma
        Assert.False(new WindowMove(1, Before, Before).ShouldRestore(Before, 76)); // hiç kaymamış
        Assert.False(new WindowMove(1, Before, []).ShouldRestore(After, 76));      // ölçümde küçültülmüştü
        Assert.True(new WindowMove(1, Before).ShouldRestore(After, 76));           // ölçümden önce çıkıldı
        Assert.Equal(Before, w.Target(After, 76));
        Assert.Equal([50, 90, 850, 690], w.Target([50, 90, 850, 690], 76));         // kullanıcının bıraktığı yer korunur
    }
}

public class IconShapeTests
{
    private static byte[] Paint(int n, Func<int, int, bool> on, byte v)
    {
        var p = new byte[n * n * 4];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
                if (on(x, y)) { var i = (y * n + x) * 4; p[i] = p[i + 1] = p[i + 2] = v; p[i + 3] = 255; }
        return p;
    }

    [Fact]
    public void SquareIsFullBleedCircleIsNot()
    {
        var square = IconShape.Analyze(Paint(64, (x, y) => x is >= 4 and < 60 && y is >= 4 and < 60, 90), 64, 64);
        Assert.True(square.FullBleed);
        Assert.False(square.Light);
        Assert.Equal(56 / 64.0, square.Width, 3);
        Assert.False(IconShape.Analyze(Paint(64, (x, y) => (x - 32) * (x - 32) + (y - 32) * (y - 32) < 900, 90), 64, 64).FullBleed);
    }

    [Fact]
    public void TinyIconInsideFrameIsSparse()
    {
        bool Framed(int x, int y) => x is 1 or 62 || y is 1 or 62 || (x is > 27 and < 37 && y is > 27 and < 37);
        Assert.True(IconShape.Analyze(Paint(64, Framed, 90), 64, 64).Sparse);
        Assert.False(IconShape.Analyze(Paint(64, (x, y) => x > 8 && y > 8, 90), 64, 64).Sparse);
    }

    [Fact]
    public void WhiteGlyphNeedsDarkPlateAndEmptyIsSafe()
    {
        Assert.True(IconShape.Analyze(Paint(32, (x, _) => x is > 10 and < 16, 255), 32, 32).Light);
        Assert.Equal(IconShape.Default, IconShape.Analyze(new byte[16 * 16 * 4], 16, 16));
    }
}

public class FullscreenTests
{
    private static readonly (int, int, int, int) Screen = (0, 0, 1920, 1080);

    [Fact]
    public void OnlyWholeScreenWindowsCount()
    {
        Assert.True(Fullscreen.Covers((0, 0, 1920, 1080), Screen, false));
        Assert.True(Fullscreen.Covers((-8, -8, 1928, 1088), Screen, false));
        Assert.False(Fullscreen.Covers((-8, -8, 1928, 1088), Screen, true)); // sıradan büyütülmüş pencere
        Assert.False(Fullscreen.Covers((0, 28, 1920, 1080), Screen, false));
        Assert.False(Fullscreen.Covers((0, 0, 1920, 1080), (1920, 0, 3840, 1080), false)); // öbür ekran
    }
}

public class SearchQueryTests
{
    [Fact]
    public void QuotesAndWildcardsCannotEscapeTheQuery()
    {
        Assert.Equal(["rapor", "2026", "OR", "x"], SearchQuery.Words("rapor' 2026\") OR %x*--"));
        Assert.Empty(SearchQuery.Words("'\"*%"));
        var sql = SearchQuery.Sql(SearchQuery.Words("özet ' OR 1=1"), 5);
        Assert.Contains("CONTAINS(System.FileName, '\"özet*\"') AND CONTAINS(System.FileName, '\"OR*\"')", sql);
    }

    [Theory]
    [InlineData("file:C:/Users/a/özet 1.txt", @"C:\Users\a\özet 1.txt")]
    [InlineData("file:///C:/x.txt", @"C:\x.txt")]
    [InlineData("mapi://abc", null)]
    [InlineData(null, null)]
    public void UrlBecomesPath(string? url, string? path) => Assert.Equal(path, SearchQuery.PathFromUrl(url));
}
