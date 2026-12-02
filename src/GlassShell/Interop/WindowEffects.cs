using System;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace GlassShell.Interop;

/// <summary>
/// DWM bulanıklık (Acrylic / Blur) efektleri. Windows'un yerel kompozitörü (DWM)
/// bulanıklığı GPU'da yapar; uygulamamız hiçbir piksel işlemi yapmaz.
/// </summary>
internal static class WindowEffects
{
    private enum AccentState
    {
        Disabled = 0,
        Gradient = 1,
        TransparentGradient = 2,
        BlurBehind = 3,
        AcrylicBlurBehind = 4,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public AccentState AccentState;
        public int AccentFlags;
        public uint GradientColor; // AABBGGRR
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    private const int WCA_ACCENT_POLICY = 19;

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    public static void Apply(IntPtr hwnd, Core.BackdropMode mode, Color tint, double tintOpacity)
    {
        var state = mode switch
        {
            Core.BackdropMode.Acrylic => AccentState.AcrylicBlurBehind,
            Core.BackdropMode.Blur => AccentState.BlurBehind,
            // Ultra Performans: bulanıklık yok, DWM sadece yarı saydam düz renk çizer
            _ => AccentState.TransparentGradient,
        };

        // Acrylic alfa 0 olursa bazı sürümlerde tamamen saydam kalıyor; en az 1.
        double alpha = mode == Core.BackdropMode.Solid ? 0.62 + tintOpacity * 0.35 : tintOpacity;
        byte a = (byte)Math.Clamp((int)(alpha * 255), 1, 255);
        uint abgr = ((uint)a << 24) | ((uint)tint.B << 16) | ((uint)tint.G << 8) | tint.R;

        var policy = new AccentPolicy { AccentState = state, AccentFlags = 0, GradientColor = abgr };
        int size = Marshal.SizeOf<AccentPolicy>();
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, ptr, false);
            var data = new WindowCompositionAttributeData { Attribute = WCA_ACCENT_POLICY, Data = ptr, SizeOfData = size };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    /// <summary>
    /// Bulanıklığın şeklini belirleyen pencere bölgesi (piksel cinsinden).
    /// topSquare=true ise üst köşeler düz kalır (ekranın üstüne yapışık çentik için).
    /// </summary>
    public static void SetRoundRegion(IntPtr hwnd, int x, int y, int w, int h, int radius, bool topSquare)
    {
        if (w <= 0 || h <= 0) return;
        int d = Math.Max(0, radius * 2);
        int top = topSquare ? y - radius - 1 : y;
        // +1: CreateRoundRectRgn sağ/alt kenarı hariç tutar
        IntPtr rgn = Native.CreateRoundRectRgn(x, top, x + w + 1, y + h + 1, d, d);
        // Başarılı olursa bölgenin sahibi artık sistem; silmemeliyiz.
        if (Native.SetWindowRgn(hwnd, rgn, true) == 0)
            Native.DeleteObject(rgn);
    }

}
