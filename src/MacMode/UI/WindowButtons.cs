using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MacMode.Core;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>
/// Tüm pencerelerde Windows'un küçült/büyüt/kapat düğmelerinin yerine kırmızı-sarı-yeşil düğmeleri gösterir.
/// Uygulamanın penceresine dokunulmaz (stil değişmez, kod yüklenmez): düğme bölgesinin tam üstüne, başlığın kendi
/// rengiyle boyanmış küçük bir örtü konur. Mac Mode kapanınca örtü yok olur, geriye hiçbir iz kalmaz.
/// <list type="bullet">
/// <item>Sıradan başlık çubuğu: çubuğun tamamı örtülür; düğmeler solda, başlık ortada (macOS'taki gibi).</item>
/// <item>Başlığını kendi çizen uygulama (Chrome, Gezgin, VS Code…): solda sekme/menü olduğundan düğmeler,
/// Windows düğmelerinin bulunduğu yere konur.</item>
/// </list>
/// </summary>
internal sealed class WindowButtons : IDisposable
{
    private const string Class = "MacModeButtons";
    private const long WS_MINIMIZEBOX = 0x20000, WS_MAXIMIZEBOX = 0x10000, WS_SYSMENU = 0x80000, WS_THICKFRAME = 0x40000;
    /// <summary>Renk ne zaman yeniden okunur: odak geçişinin sonunda ve yavaş açılan uygulama içeriğini çizince.</summary>
    private static readonly int[] SettleMs = [110, 110, 110, 700, 1500];
    private const double CaptionHeight = 31, Spacing = 22, Radius = 7;
    private static readonly Geometry[] Glyphs = [.. Ui.Lights.Select(l => Theme.Frozen(l.Glyph))];

    private sealed class Overlay
    {
        public required IntPtr Target, Hwnd;
        /// <summary>
        /// Fareyi alan pencere. Sıradan başlıkta örtünün kendisi tıklamayı geçirir (sürükleme, kenara yaslama, çift tıklama
        /// ve sağ tık Windows'un kendi başlığına gider); yalnızca düğmelerin üstünde görünmez ikinci bir pencere durur.
        /// </summary>
        public required IntPtr Hit;
        public required bool Standard;
        public long Style;
        public CaptionButtons Buttons;
        public RECT Bounds, Frame;
        public double Scale;
        public bool Zoomed, Active, Inside;
        public string Title = "";
        /// <summary>Başlığın sütun renkleri (BGRA); sıradan başlıkta tek renk yeter.</summary>
        public byte[]? Colors;
        public int Hover = -1, Pressed = -1;
        public bool Shown, Dirty = true;
        public (int, int, long, bool) HitFor;
        public IntPtr[] Windows => Hit == Hwnd ? [Hwnd] : [Hwnd, Hit];
    }

    private readonly Dictionary<IntPtr, Overlay> _byTarget = [], _byHwnd = [];
    /// <summary>Düğmeleri bulunamayan pencereler: kaç kez denendi.</summary>
    private readonly Dictionary<IntPtr, int> _unknown = [];
    private readonly Dictionary<uint, bool> _controllable = [];
    /// <summary>Son okunan başlık renkleri: düğmeler yeniden kurulurken (ör. görünüm değişince) pencere örtülüyse kullanılır.</summary>
    private static readonly Dictionary<IntPtr, byte[]> Seen = [];
    private readonly Func<IntPtr, MonitorInfo?> _screenOf;
    // Pencere sınıfı süreç boyunca bir kez kaydedilir; ayarla kapatılıp açılsa da aynı yordam yaşar
    private static readonly Native.WndProc Proc = (h, msg, w, l) => _current is { } c ? c.WndProc(h, msg, w, l) : Native.DefWindowProc(h, msg, w, l);
    private static WindowButtons? _current;
    private readonly DispatcherTimer _settle, _hold;
    private readonly uint _own = (uint)Environment.ProcessId;
    private IntPtr _active;
    private int _settleSteps;
    private Overlay? _holding;

    public Action<IntPtr> Minimize { get; init; } = WindowTracker.Minimize;

    public WindowButtons(Func<IntPtr, MonitorInfo?> screenOf)
    {
        _screenOf = screenOf;
        _current = this;
        var wc = new Native.WNDCLASS { style = 8 /* CS_DBLCLKS */, lpfnWndProc = Proc, hInstance = Native.GetModuleHandle(null), hCursor = Native.LoadCursor(IntPtr.Zero, 32512), lpszClassName = Class };
        Native.RegisterClass(ref wc);
        // Başlık rengi odak değişince kısa bir geçişle değişir; geçiş bitince yeniden okunur.
        _settle = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(110) };
        _settle.Tick += (_, _) => { if (++_settleSteps >= SettleMs.Length) _settle.Stop(); else _settle.Interval = TimeSpan.FromMilliseconds(SettleMs[_settleSteps]); Log.Try("Düğme rengi", Settle); };
        _hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _hold.Tick += (_, _) => { _hold.Stop(); if (_holding is { Hover: 2, Pressed: -1 } o) ShowTiling(o); };
    }

    public int Count => _byTarget.Values.Count(o => o.Shown);
    public IntPtr OverlayOf(IntPtr target) => _byTarget.TryGetValue(target, out var o) && o.Shown ? o.Hwnd : IntPtr.Zero;

    // ---- Pencereleri izleme ----

    /// <summary>Tüm pencereleri tarar: yenilere örtü koyar, kapananlarınkini kaldırır.</summary>
    public void Sync(IntPtr active)
    {
        var start = Environment.TickCount64;
        SetActive(active);
        var seen = new HashSet<IntPtr>();
        Native.EnumWindows((h, _) => { if (Eligible(h)) seen.Add(h); return true; }, IntPtr.Zero);
        foreach (var o in _byTarget.Values.Where(o => !seen.Contains(o.Target)).ToList()) Remove(o);
        foreach (var h in _unknown.Keys.Where(h => !Native.IsWindow(h)).ToList()) _unknown.Remove(h);
        foreach (var h in Seen.Keys.Where(h => !Native.IsWindow(h)).ToList()) Seen.Remove(h);
        var fresh = false;
        foreach (var h in seen) { var known = _byTarget.ContainsKey(h); Update(h); fresh |= !known; }
        foreach (var o in _byTarget.Values) if (o.Shown && Sample(o)) Paint(o);
        if (fresh) Settle(steps: SettleMs.Length);
        if (Environment.TickCount64 - start is var ms && ms > 250) Log.Info($"Pencere düğmeleri yavaş güncellendi: {ms} ms, {seen.Count} pencere");
    }

    /// <summary>Tek pencere taşındı, boyutlandı ya da adı değişti.</summary>
    public void Follow(IntPtr h)
    {
        if (!Eligible(h)) { if (_byTarget.TryGetValue(h, out var o)) Conceal(o); return; }
        Update(h);
        Settle(steps: 1);
    }

    public void SetActive(IntPtr h)
    {
        if (h == _active) return;
        var old = _active;
        _active = h;
        foreach (var x in new[] { old, h })
            if (_byTarget.TryGetValue(x, out var o)) { o.Dirty = true; if (Eligible(x)) Update(x); }
        Settle(steps: SettleMs.Length);
    }

    public void Conceal(IntPtr target) { if (_byTarget.TryGetValue(target, out var o)) Conceal(o); }

    /// <param name="steps">Kalan okuma sayısı; süren bir dizi kısaltılmaz</param>
    private void Settle(int steps)
    {
        _settleSteps = Math.Min(_settle.IsEnabled ? _settleSteps : SettleMs.Length, steps >= SettleMs.Length ? 0 : SettleMs.Length - steps);
        _settle.Interval = TimeSpan.FromMilliseconds(steps == 1 ? 110 : SettleMs[_settleSteps]);
        _settle.Stop();
        _settle.Start();
    }

    private void Settle()
    {
        foreach (var h in _unknown.Where(u => u.Value < 4).Select(u => u.Key).ToList()) if (Eligible(h)) Update(h);
        foreach (var o in _byTarget.Values) if (o.Shown && Sample(o)) Paint(o);
    }

    private bool Eligible(IntPtr h)
    {
        if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.IsCloaked(h)) return false;
        var style = (long)Native.GetWindowLongPtr(h, Native.GWL_STYLE);
        if ((style & Native.WS_CAPTION) != Native.WS_CAPTION || (style & WS_SYSMENU) == 0) return false;
        var ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
        if ((ex & (Native.WS_EX_TOOLWINDOW | 0x400000 /* sağdan sola */ | Native.WS_EX_TRANSPARENT)) != 0) return false;
        Native.GetWindowThreadProcessId(h, out var pid);
        if (pid == _own || !Controllable(pid) || _screenOf(h) is not { } m) return false;
        var r = Native.VisibleBounds(h);
        if (r.Width < 140 * m.Scale || r.Height < 50 * m.Scale) return false;
        return Native.ClassName(h) is not ("Progman" or "WorkerW" or "Windows.UI.Core.CoreWindow");
    }

    /// <summary>
    /// Yönetici olarak çalışan pencereye (ör. Görev Yöneticisi) Windows, sıradan uygulamaların komut göndermesine
    /// izin vermez. Çalışmayan düğme göstermektense onların kendi düğmeleri bırakılır.
    /// </summary>
    private bool Controllable(uint pid)
    {
        if (_controllable.TryGetValue(pid, out var ok)) return ok;
        return _controllable[pid] = Environment.IsPrivilegedProcess || !Native.IsElevated(pid);
    }

    private void Update(IntPtr h)
    {
        if (_screenOf(h) is not { } m) return;
        var style = (long)Native.GetWindowLongPtr(h, Native.GWL_STYLE);
        var zoomed = Native.IsZoomed(h);
        var frame = Native.VisibleBounds(h);
        _byTarget.TryGetValue(h, out var o);
        if (o == null || o.Zoomed != zoomed || Math.Abs(o.Scale - m.Scale) > .001)
        {
            // İlk kez görülüyor ya da büyütüldü/küçüldü: düğmelerin yerini yeniden sor
            var tries = _unknown.GetValueOrDefault(h);
            if (o == null && tries >= 4) return;
            var standard = CaptionBottom(h, frame) is var c && c >= 20 * m.Scale;
            // Yalnızca başlığını kendi çizen, tanımadığımız uygulamalara sorulur: arka planda uyutulmuş bir UWP
            // uygulaması (Ayarlar gibi) yanıt vermez, arayüzü bekletir.
            CaptionButtons? buttons = standard ? new(0, (int)Math.Min(c, CaptionHeight * m.Scale))
                : Native.ClassName(h) is "CabinetWClass" or "ApplicationFrameWindow" or "WinUIDesktopWin32WindowClass"
                    ? new((int)(3 * 46 * m.Scale) + 1, (int)(32 * m.Scale)) // Windows'un kendi başlık bileşeni: düğmeler hep 46 × 32
                    : Scan(h, frame, m.Scale);
            if (buttons is not { } b)
            {
                _unknown[h] = tries + 1;
                if (o != null) Conceal(o); // eski yerinde bırakma
                Settle(steps: 2);
                return;
            }
            _unknown.Remove(h);
            if (o != null && o.Standard != standard) { Destroy(o); o = null; }
            if (o == null)
            {
                var view = Create(through: standard);
                o = new Overlay { Target = h, Standard = standard, Hwnd = view, Hit = standard ? Create(through: false) : view };
                if (o.Hwnd == IntPtr.Zero || o.Hit == IntPtr.Zero) return;
                _byTarget[h] = _byHwnd[o.Hwnd] = _byHwnd[o.Hit] = o;
            }
            (o.Standard, o.Buttons, o.Zoomed, o.Scale, o.Dirty) = (standard, b, zoomed, m.Scale, true);
        }

        var inset = zoomed ? 0 : 1; // pencerenin 1 piksellik kenar çizgisi görünsün
        var top = frame.Top + inset;
        var bounds = o.Standard ? new RECT(frame.Left + inset, top, frame.Right - inset, frame.Top + o.Buttons.Bottom - 1)
            : new RECT(Math.Max(frame.Left, frame.Right - o.Buttons.FromRight), top, frame.Right - inset, frame.Top + o.Buttons.Bottom);
        if (bounds.Width < 40 || bounds.Height < 12) { Conceal(o); return; }
        var title = o.Standard ? Native.WindowText(h) : "";
        var active = h == _active;
        var resized = bounds.Width != o.Bounds.Width || bounds.Height != o.Bounds.Height;
        var moved = !bounds.SameAs(o.Bounds);
        if (resized || title != o.Title || active != o.Active || style != o.Style) o.Dirty = true;
        (o.Bounds, o.Frame, o.Title, o.Active, o.Style) = (bounds, frame, title, active, style);
        if (o.Colors == null || resized && !o.Standard) Sample(o);

        if (o.Dirty) Paint(o);
        else if (moved)
            Native.SetWindowPos(o.Hwnd, IntPtr.Zero, bounds.Left, bounds.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        if (o.Hit != o.Hwnd && (bounds.Width, bounds.Height, style, zoomed) != o.HitFor) { PaintHit(o); o.HitFor = (bounds.Width, bounds.Height, style, zoomed); }
        else if (o.Hit != o.Hwnd && moved) Native.SetWindowPos(o.Hit, IntPtr.Zero, bounds.Left, bounds.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        Order(o);
    }

    /// <summary>Örtü, hedefinin hemen üstünde durur: hedefin menüleri ve öndeki pencereler onu örter.</summary>
    private static void Order(Overlay o)
    {
        Stack(o.Hwnd, o.Target, o.Shown);
        if (o.Hit != o.Hwnd) Stack(o.Hit, o.Hwnd, o.Shown);
        o.Shown = true;
    }

    private static void Stack(IntPtr h, IntPtr below, bool shown)
    {
        const uint keep = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
        if (!shown || Native.GetWindow(h, 2) != below)
        {
            var above = Native.GetWindow(below, 3); // GW_HWNDPREV
            if (above != h) Native.SetWindowPos(h, above, 0, 0, 0, 0, keep | Native.SWP_SHOWWINDOW);
            else if (!shown) Native.ShowWindow(h, Native.SW_SHOWNA);
        }
        // Dock gibi "her zaman üstte" bir pencerenin altına yerleştirmek örtüyü de öyle yapmış olmamalı
        static bool Top(IntPtr h) => ((long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) != 0;
        if (Top(h) && !Top(below)) Native.SetWindowPos(h, Native.HWND_NOTOPMOST, 0, 0, 0, 0, keep);
    }

    /// <summary>Pencerelerin üst üste sırası değişti: örtüler yine pencerelerinin hemen üstüne.</summary>
    public void Restack() { foreach (var o in _byTarget.Values) if (o.Shown && Native.IsWindowVisible(o.Target)) Order(o); }

    private static void Conceal(Overlay o)
    {
        if (!o.Shown) return;
        (o.Shown, o.Hover, o.Pressed, o.Inside, o.Dirty) = (false, -1, -1, false, true);
        foreach (var w in o.Windows) Native.ShowWindow(w, Native.SW_HIDE);
    }

    private void Remove(Overlay o)
    {
        // Simge durumundaki ya da başka masaüstündeki pencere geri gelebilir: örtü saklanır
        if (Native.IsWindow(o.Target)) { Conceal(o); return; }
        Destroy(o);
    }

    private void Destroy(Overlay o)
    {
        _byTarget.Remove(o.Target);
        if (_holding == o) _holding = null;
        foreach (var w in o.Windows) { _byHwnd.Remove(w); Native.DestroyWindow(w); }
    }

    /// <summary>Görünen çerçevenin üstünden istemci alanına uzaklık; 0 = uygulama başlığını kendi çiziyor.</summary>
    private static int CaptionBottom(IntPtr h, RECT frame)
    {
        var p = new POINT();
        return Native.ClientToScreen(h, ref p) ? p.Y - frame.Top : 0;
    }

    private static CaptionButtons? Scan(IntPtr h, RECT frame, double scale)
    {
        var silent = false; // bir pencere yanıt vermediyse gerisi sorulmaz
        int Ask(IntPtr w, int x, int y)
        {
            if (silent) return CaptionScan.Failed;
            if (Native.SendMessageTimeout(w, Native.WM_NCHITTEST, IntPtr.Zero, (y << 16) | (x & 0xFFFF), 2 /* ABORTIFHUNG */, 60, out var hit) != IntPtr.Zero) return (int)hit;
            silent = true;
            return CaptionScan.Failed;
        }
        return CaptionScan.Find((x, y) => Hit(h, frame.Left + x, frame.Top + y, Ask), frame.Width, scale) ?? CaptionScan.Find(ChildHit(h, frame, scale, Ask), frame.Width, scale);
    }

    /// <summary>Noktanın ne olduğunu pencereye, gerekirse oradaki alt pencereye sorar (WinUI düğmeleri alt penceredir).</summary>
    private static int Hit(IntPtr top, int x, int y, Func<IntPtr, int, int, int> ask)
    {
        var h = top;
        for (var depth = 0; depth < 5; depth++)
        {
            var hit = ask(h, x, y);
            if (hit is CaptionScan.Failed or 8 or 9 or 20 or 21) return hit;
            var p = new POINT { X = x, Y = y };
            Native.ScreenToClient(h, ref p);
            var child = Native.ChildWindowFromPointEx(h, p, 1 /* CWP_SKIPINVISIBLE */);
            if (child == IntPtr.Zero || child == h) return hit;
            h = child;
        }
        return 0;
    }

    /// <summary>Üstteki alt pencere "bana sorma" (HTTRANSPARENT) derse altındakilere de sorar: başlığın sağ ucundaki tüm alt pencereler.</summary>
    private static Func<int, int, int> ChildHit(IntPtr top, RECT frame, double scale, Func<IntPtr, int, int, int> ask)
    {
        var list = new List<(IntPtr H, RECT R)>();
        Native.EnumChildWindows(top, (h, _) =>
        {
            if (Native.IsWindowVisible(h) && Native.GetWindowRect(h, out var r) && r.Right > frame.Right - 150 * scale && r.Top < frame.Top + 20 * scale && r.Bottom > frame.Top) list.Add((h, r));
            return list.Count < 24;
        }, IntPtr.Zero);
        return (x, y) =>
        {
            x += frame.Left;
            y += frame.Top;
            foreach (var (h, r) in list)
                if (x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom && ask(h, x, y) is var hit && hit is (CaptionScan.Failed or 8 or 9 or 20 or 21)) return hit;
            return 0;
        };
    }

    // ---- Çizim ----

    /// <summary>Başlığın o anki rengini ekrandan okur. Renk değiştiyse true.</summary>
    private static bool Sample(Overlay o)
    {
        var b = o.Bounds;
        // Sıradan başlıkta örtünün açıkta bıraktığı son satırdan tek piksel; ötekilerde düğmelerin hemen solundaki sütun
        var r = o.Standard ? new RECT(b.Left + (int)(20 * o.Scale), b.Bottom, b.Left + (int)(20 * o.Scale) + 1, b.Bottom + 1) : new RECT(b.Left - 2, b.Top, b.Left - 1, b.Bottom);
        bool Clear(int x, int y) => Native.GetAncestor(Native.WindowFromPoint(new POINT { X = x, Y = y }), 2) == o.Target;
        byte[]? px;
        if (Clear(r.Left, r.Top) && Clear(r.Left, (r.Top + r.Bottom) / 2) && Clear(r.Left, r.Bottom - 1)) px = ScreenGrab.Screen(r);
        else
        {
            // Önünde başka pencere var: bilinen renk kalsın; hiç okunmadıysa başlığın açıkta kalan bir noktası yeter
            if (o.Colors != null) return false;
            if (!Seen.TryGetValue(o.Target, out px))
                for (int x = r.Left, y = b.Bottom - 4; x > o.Frame.Left + 8 && px == null; x -= 24) if (Clear(x, y)) px = ScreenGrab.Screen(new RECT(x, y, x + 1, y + 1));
        }
        if (px == null) return false;
        Seen[o.Target] = px;
        if (o.Colors != null && o.Colors.AsSpan().SequenceEqual(px)) return false;
        o.Colors = px;
        return true;
    }

    private static void Paint(Overlay o)
    {
        int w = o.Bounds.Width, h = o.Bounds.Height;
        double s = o.Scale, dw = w / s, dh = h / s;
        var px = o.Colors ?? (Theme.Dark ? [0x20, 0x20, 0x20, 255] : [0xF3, 0xF3, 0xF3, 255]);
        var rows = px.Length / 4;
        var opaque = (byte[])px.Clone();
        double lum = 0;
        for (var i = 0; i < px.Length; i += 4) { opaque[i + 3] = 255; lum += (.114 * px[i] + .587 * px[i + 1] + .299 * px[i + 2]) / 255 / rows; }
        var dark = lum < .5;
        var column = BitmapSource.Create(1, rows, 96, 96, PixelFormats.Bgra32, null, opaque, 4);

        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.NearestNeighbor);
        using (var dc = v.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(s, s));
            if (!o.Zoomed) dc.PushClip(TopRounded(dw, dh, 7, left: o.Standard));
            dc.DrawImage(column, new Rect(0, 0, dw, dh));
            if (!o.Zoomed) dc.Pop();
            if (o.Standard && o.Title.Length > 0)
            {
                var ink = dark ? Theme.B(o.Active ? 0xE6FFFFFF : 0x73FFFFFF) : Theme.B(o.Active ? 0xD9000000 : 0x66000000);
                var t = new FormattedText(o.Title, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Theme.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 12.5, ink, s)
                {
                    MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis, MaxTextWidth = Math.Max(10, dw - 184),
                };
                dc.DrawText(t, new Point(Math.Max(92, (dw - t.Width) / 2), (dh - t.Height) / 2));
            }
            for (var i = 0; i < 3; i++) Light(dc, o, i, new Point(LightX(o, i), dh / 2), dark);
        }
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(v);
        var pixels = new byte[w * h * 4];
        bmp.CopyPixels(pixels, w * 4, 0);
        ScreenGrab.UpdateLayered(o.Hwnd, o.Bounds.Left, o.Bounds.Top, w, h, pixels);
        o.Dirty = false;
    }

    /// <summary>Tıklanabilir yerler: soldaki Mac düğmeleri ve sağda örtülen Windows düğmeleri (yanlışlıkla basılmasın).</summary>
    private static void PaintHit(Overlay o)
    {
        int w = o.Bounds.Width, h = o.Bounds.Height;
        int left = (int)((LightX(o, 2) + 12) * o.Scale), right = w - (int)(((o.Style & (WS_MINIMIZEBOX | WS_MAXIMIZEBOX)) != 0 ? 3 : 1) * 47 * o.Scale);
        var top = o.Zoomed || (o.Style & WS_THICKFRAME) == 0 ? 0 : (int)(4 * o.Scale); // üst kenardan boyutlandırma Windows'a kalsın
        var px = new byte[w * h * 4];
        for (var y = top; y < h; y++)
            for (var x = 0; x < w; x++)
                if (x < left || x >= right) px[(y * w + x) * 4 + 3] = 1; // gözle görülmez, ama fareyi yakalar
        ScreenGrab.UpdateLayered(o.Hit, o.Bounds.Left, o.Bounds.Top, w, h, px);
    }

    private static void Light(DrawingContext dc, Overlay o, int i, Point c, bool dark)
    {
        var l = Ui.Lights[i];
        var on = Enabled(o, i) && (o.Active || o.Inside);
        // macOS 27: arkadaki pencerenin düğmeleri içi boş halkadır
        if (on) dc.DrawEllipse(Theme.B(l.Fill), new Pen(Theme.B(l.Edge), .6), c, Radius - .3, Radius - .3);
        else dc.DrawEllipse(null, new Pen(Theme.B(dark ? 0x66FFFFFFu : 0x4D000000u), 1.3), c, Radius - .65, Radius - .65);
        if (o.Pressed == i && o.Hover == i) dc.DrawEllipse(Theme.B(0x40000000), null, c, Radius, Radius);
        if (!o.Inside || !Enabled(o, i)) return;
        dc.PushTransform(new TranslateTransform(c.X - Radius, c.Y - Radius));
        dc.PushTransform(new ScaleTransform(Radius / 6, Radius / 6)); // simgeler 12 birimlik ızgarada
        dc.DrawGeometry(l.Filled ? Theme.B(l.Ink) : null, l.Filled ? null : new Pen(Theme.B(l.Ink), 1.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Glyphs[i]);
        dc.Pop();
        dc.Pop();
    }

    private static Geometry TopRounded(double w, double h, double r, bool left)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, h), true, true);
            c.LineTo(new Point(0, left ? r : 0), false, false);
            if (left) c.ArcTo(new Point(r, 0), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new Point(w - r, 0), false, false);
            c.ArcTo(new Point(w, r), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new Point(w, h), false, false);
        }
        g.Freeze();
        return g;
    }

    private static bool Enabled(Overlay o, int i) => i == 0 || (o.Style & (i == 1 ? WS_MINIMIZEBOX : WS_MAXIMIZEBOX)) != 0;

    /// <summary>Düğme merkezinin örtü içindeki yeri (DIP).</summary>
    private static double LightX(Overlay o, int i) => o.Standard ? 20 + i * Spacing : o.Bounds.Width / o.Scale - 21 - (2 - i) * Spacing;

    // ---- Fare ----

    private static int LightAt(Overlay o, int x)
    {
        for (var i = 0; i < 3; i++) if (Math.Abs(x / o.Scale - LightX(o, i)) <= Spacing / 2) return Enabled(o, i) ? i : -1;
        return -1;
    }

    private static bool InGroup(Overlay o, int x) => x / o.Scale is var d && d >= LightX(o, 0) - 12 && d <= LightX(o, 2) + 12;

    private IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        if (!_byHwnd.TryGetValue(h, out var o)) return Native.DefWindowProc(h, msg, w, l);
        int x = (short)((long)l & 0xFFFF), y = (short)(((long)l >> 16) & 0xFFFF);
        switch (msg)
        {
            case Native.WM_MOUSEACTIVATE: return 3; // MA_NOACTIVATE: kırmızıya basmak pencereyi öne getirmez (macOS'taki gibi)
            case Native.WM_MOUSEMOVE:
                var t = new Native.TRACKMOUSEEVENT { cbSize = Marshal.SizeOf<Native.TRACKMOUSEEVENT>(), dwFlags = 2 /* TME_LEAVE */, hwndTrack = h };
                Native.TrackMouseEvent(ref t);
                Hover(o, LightAt(o, x), InGroup(o, x));
                Native.SetCursor(Native.LoadCursor(IntPtr.Zero, 32512));
                return 0;
            case Native.WM_MOUSELEAVE: Hover(o, -1, false); return 0;
            case Native.WM_LBUTTONDOWN:
                _hold.Stop();
                if (LightAt(o, x) is var i && i >= 0) { o.Pressed = i; Native.SetCapture(h); Paint(o); return 0; }
                if (Native.GetForegroundWindow() != o.Target) WindowTracker.Activate(Native.IsWindowEnabled(o.Target) ? o.Target : Native.GetLastActivePopup(o.Target));
                return 0;
            case Native.WM_LBUTTONDBLCLK:
                if (LightAt(o, x) >= 0) goto case Native.WM_LBUTTONDOWN;
                if (Enabled(o, 2) && Native.IsWindowEnabled(o.Target)) WindowTracker.ToggleZoom(o.Target);
                return 0;
            case Native.WM_LBUTTONUP:
                if (o.Pressed < 0) return 0;
                var (p, same) = (o.Pressed, LightAt(o, x) == o.Pressed && y >= 0 && y < o.Bounds.Height);
                o.Pressed = -1;
                Native.ReleaseCapture();
                Paint(o);
                if (same) Press(o, p);
                return 0;
            case Native.WM_CAPTURECHANGED: if (o.Pressed >= 0) { o.Pressed = -1; Paint(o); } return 0;
            case Native.WM_SETCURSOR: return 1;
        }
        return Native.DefWindowProc(h, msg, w, l);
    }

    private void Hover(Overlay o, int light, bool inside)
    {
        if (light == o.Hover && inside == o.Inside) return;
        (o.Hover, o.Inside) = (light, inside);
        _hold.Stop();
        if (light == 2) { _holding = o; _hold.Start(); }
        Paint(o);
    }

    private void Press(Overlay o, int light)
    {
        // Uygulama kendi açtığı bir pencereyi bekliyorsa (ör. "Kaydedilsin mi?") önce onu göster
        if (!Native.IsWindowEnabled(o.Target)) { WindowTracker.Activate(Native.GetLastActivePopup(o.Target)); return; }
        switch (light)
        {
            case 0: WindowTracker.CloseWindow(o.Target); break;
            case 1: Minimize(o.Target); break;
            default: WindowTracker.ToggleZoom(o.Target); break;
        }
    }

    /// <summary>Yeşil düğmenin üzerinde bekleyince: macOS'taki "Taşı ve Yeniden Boyutlandır" menüsü.</summary>
    private void ShowTiling(Overlay o)
    {
        if (_screenOf(o.Target) is not { } m) return;
        var h = o.Target;
        MenuEntry Go(string title, Tile t) => new(title, () => Tiling.Apply(h, t));
        MacMenu.Show(m, o, [
            new("Taşı ve Yeniden Boyutlandır", Header: true), Go("Sol", Tile.Left), Go("Sağ", Tile.Right), Go("Üst", Tile.Top), Go("Alt", Tile.Bottom),
            MenuEntry.Separator, Go("Doldur", Tile.Fill), Go("Ortala", Tile.Center),
        ], o.Bounds.Left + (int)((LightX(o, 2) - 12) * o.Scale), o.Bounds.Bottom + m.Px(2));
    }

    private static IntPtr Create(bool through) => Native.CreateWindowEx((uint)(Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | (through ? Native.WS_EX_TRANSPARENT : 0)), Class, "Mac Mode", 0x80000000, 0, 0, 1, 1,
        IntPtr.Zero, IntPtr.Zero, Native.GetModuleHandle(null), IntPtr.Zero);

    public void Dispose()
    {
        _settle.Stop();
        _hold.Stop();
        foreach (var h in _byHwnd.Keys.ToList()) Native.DestroyWindow(h);
        _byTarget.Clear();
        _byHwnd.Clear();
        if (_current == this) _current = null;
    }
}
