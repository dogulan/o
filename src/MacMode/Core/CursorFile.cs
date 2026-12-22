using System.Text;

namespace MacMode.Core;

/// <summary>32-bit BGRA karelerden .cur / .ani dosyası üretir.</summary>
public static class CursorFile
{
    /// <param name="bgra">Yukarıdan aşağı, önceden çarpılmamış (straight) alfa.</param>
    public static byte[] BuildCur(byte[] bgra, int size, int hotX, int hotY)
    {
        if (bgra.Length != size * size * 4) throw new ArgumentException("Boyut uyuşmuyor", nameof(bgra));
        var maskStride = (size + 31) / 32 * 4;
        var imageBytes = 40 + bgra.Length + maskStride * size;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((short)0); w.Write((short)2); w.Write((short)1);
        w.Write((byte)(size >= 256 ? 0 : size)); w.Write((byte)(size >= 256 ? 0 : size));
        w.Write((byte)0); w.Write((byte)0);
        w.Write((short)Math.Clamp(hotX, 0, size - 1)); w.Write((short)Math.Clamp(hotY, 0, size - 1));
        w.Write(imageBytes); w.Write(22);
        // BITMAPINFOHEADER: yükseklik iki kat (renk + maske)
        w.Write(40); w.Write(size); w.Write(size * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (var y = size - 1; y >= 0; y--) w.Write(bgra, y * size * 4, size * 4);
        var row = new byte[maskStride];
        for (var y = size - 1; y >= 0; y--)
        {
            Array.Clear(row);
            for (var x = 0; x < size; x++)
                if (bgra[(y * size + x) * 4 + 3] == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
            w.Write(row);
        }
        return ms.ToArray();
    }

    /// <param name="jiffies">Kare süresi (1/60 sn).</param>
    public static byte[] BuildAni(IReadOnlyList<byte[]> curFrames, int jiffies)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        void Tag(string t) => w.Write(Encoding.ASCII.GetBytes(t));
        var framBytes = 4 + curFrames.Sum(f => 8 + f.Length + (f.Length & 1));
        Tag("RIFF"); w.Write(4 + 8 + 36 + 8 + framBytes); Tag("ACON");
        Tag("anih"); w.Write(36);
        w.Write(36); w.Write(curFrames.Count); w.Write(curFrames.Count);
        w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        w.Write(jiffies); w.Write(1); // AF_ICON
        Tag("LIST"); w.Write(framBytes); Tag("fram");
        foreach (var f in curFrames)
        {
            Tag("icon"); w.Write(f.Length); w.Write(f);
            if ((f.Length & 1) == 1) w.Write((byte)0);
        }
        return ms.ToArray();
    }
}
