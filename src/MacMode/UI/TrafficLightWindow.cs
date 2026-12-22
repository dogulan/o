using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using MacMode.Interop;
using MacMode.Sys;

namespace MacMode.UI;

/// <summary>
/// Etkin pencerenin kırmızı-sarı-yeşil düğmeleri. Pencereye dokunmadan (enjeksiyonsuz) onu izleyen küçük
/// bir kapsüldür. Üstte yer varsa pencerenin sol üst kenarına oturur ve hiçbir içeriği örtmez; yer yoksa
/// yalnızca o bölge gerçekten boş başlık çubuğuysa içeride gösterilir, değilse gizlenir.
/// </summary>
internal sealed class TrafficLightWindow : ShellWindow
{
    private const double W = 68, H = 24, Gap = 4;
    private const long WS_MINIMIZEBOX = 0x20000, WS_MAXIMIZEBOX = 0x10000, WS_SYSMENU = 0x80000;
    private IntPtr _target;
    private long _style;
    private bool _shown, _dark;

    public TrafficLightWindow() : base(activatable: false, perPixelAlpha: true) => Topmost = false;

    /// <param name="target">Sıfır ise gizlenir.</param>
    public void Follow(IntPtr target, Func<IntPtr, MonitorInfo?> screenOf)
    {
        if (target == IntPtr.Zero || !Native.IsWindowVisible(target) || Native.IsIconic(target) || Native.IsCloaked(target)) { Conceal(); return; }
        var style = (long)Native.GetWindowLongPtr(target, Native.GWL_STYLE);
        // Başlık çubuğu ya da sistem menüsü olmayan yüzeyler (menü, açılır panel, oyun) düğme almaz
        if ((style & Native.WS_CAPTION) != Native.WS_CAPTION || (style & WS_SYSMENU) == 0 || screenOf(target) is not { } m) { Conceal(); return; }

        var r = Native.VisibleBounds(target);
        int w = m.Px(W), h = m.Px(H), gap = m.Px(Gap), barBottom = m.Bounds.Top + m.Px(MenuBarWindow.BarHeight);
        int x = r.Left, y = r.Top - h - gap;
        if (x + w > m.Bounds.Right || x < m.Bounds.Left) x = Math.Clamp(x, m.Bounds.Left, Math.Max(m.Bounds.Left, m.Bounds.Right - w));
        if (y < barBottom)
        {
            (x, y) = (Math.Max(r.Left, m.Bounds.Left) + m.Px(6), Math.Max(r.Top, barBottom) + m.Px(4));
            if (!OnEmptyCaption(target, x, y, w, h)) { Conceal(); return; }
        }

        if (target != _target || style != _style || _dark != Theme.Dark)
        {
            (_target, _style, _dark) = (target, style, Theme.Dark);
            var t = target;
            var lights = Ui.TrafficLights(() => WindowTracker.CloseWindow(t), (style & WS_MINIMIZEBOX) != 0 ? () => WindowTracker.Minimize(t) : null,
                (style & WS_MAXIMIZEBOX) != 0 ? () => WindowTracker.ToggleZoom(t) : null);
            lights.HorizontalAlignment = HorizontalAlignment.Center;
            Content = new Border { CornerRadius = new CornerRadius(H / 2), Background = Theme.PanelSolid, BorderBrush = Theme.Hairline, BorderThickness = new Thickness(.8), Child = lights };
        }
        Place(new RECT(x, y, x + w, y + h));
        if (!_shown) { _shown = true; Show(); }
        // Hedefin hemen üstünde kal: hedefin menüleri ve diğer "her zaman üstte" pencereler kapsülün üzerinde görünür
        var above = Native.GetWindow(target, 3); // GW_HWNDPREV
        if (above != Hwnd) Native.SetWindowPos(Hwnd, above, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    private void Conceal()
    {
        if (!_shown) return;
        _shown = false;
        Hide();
    }

    /// <summary>Kapsülün oturacağı yer sürüklenebilir başlık mı, yoksa sekme/menü/düğme mi?</summary>
    private static bool OnEmptyCaption(IntPtr target, int x, int y, int w, int h)
    {
        for (var i = 0; i < 4; i++)
        {
            int px = x + w * i / 3, py = y + h / 2;
            var pos = (IntPtr)((py << 16) | (px & 0xFFFF));
            if (Native.SendMessageTimeout(target, Native.WM_NCHITTEST, IntPtr.Zero, pos, 2 /* ABORTIFHUNG */, 30, out var hit) == IntPtr.Zero) return false;
            if (hit != 2 && hit != 3) return false; // HTCAPTION, HTSYSMENU
        }
        return true;
    }
}
