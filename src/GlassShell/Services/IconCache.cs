using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using GlassShell.Core;
using GlassShell.Interop;

namespace GlassShell.Services;

/// <summary>
/// Uygulama simgeleri ve görünen adları. Her dosya için bir kez çıkarılıp bellekte tutulur
/// (48 px; tipik bir Dock için toplamda birkaç yüz KB).
/// </summary>
public static class IconCache
{
    private static readonly Dictionary<string, BitmapSource?> Icons = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);
    private static IImageList? _jumbo;

    public static BitmapSource? ForPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (Icons.TryGetValue(path, out var cached)) return cached;
        BitmapSource? bmp = null;
        try
        {
            var info = new ShellNative.SHFILEINFO();
            ShellNative.SHGetFileInfo(path, 0, ref info, (uint)System.Runtime.InteropServices.Marshal.SizeOf<ShellNative.SHFILEINFO>(), ShellNative.SHGFI_SYSICONINDEX);
            if (_jumbo is null)
            {
                var iid = typeof(IImageList).GUID;
                ShellNative.SHGetImageList(ShellNative.SHIL_EXTRALARGE, ref iid, out _jumbo);
            }
            if (_jumbo is not null && _jumbo.GetIcon(info.iIcon, 1 /*ILD_TRANSPARENT*/, out IntPtr hIcon) == 0 && hIcon != IntPtr.Zero)
            {
                bmp = FromHIcon(hIcon);
                Native.DestroyIcon(hIcon);
            }
        }
        catch (Exception ex)
        {
            Log.Error($"Simge alınamadı: {path}", ex);
        }
        Icons[path] = bmp;
        return bmp;
    }

    /// <summary>Pencerenin kendi simgesi (dosya simgesi alınamayan uygulamalar için yedek).</summary>
    public static BitmapSource? ForWindow(IntPtr hwnd)
    {
        try
        {
            ShellNative.SendMessageTimeout(hwnd, ShellNative.WM_GETICON, new IntPtr(ShellNative.ICON_BIG), IntPtr.Zero,
                ShellNative.SMTO_ABORTIFHUNG, 100, out IntPtr h);
            if (h == IntPtr.Zero) h = ShellNative.GetClassLongPtr(hwnd, ShellNative.GCLP_HICON);
            return h == IntPtr.Zero ? null : FromHIcon(h); // pencereye ait simge: yok etmiyoruz
        }
        catch
        {
            return null;
        }
    }

    private static BitmapSource FromHIcon(IntPtr hIcon)
    {
        var src = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        src.Freeze();
        return src;
    }

    /// <summary>Exe için "Google Chrome" gibi okunaklı ad; .lnk için dosya adı.</summary>
    public static string DisplayName(string path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        if (Names.TryGetValue(path, out var n)) return n;
        string name = Path.GetFileNameWithoutExtension(path);
        try
        {
            if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            {
                var vi = FileVersionInfo.GetVersionInfo(path);
                if (!string.IsNullOrWhiteSpace(vi.FileDescription)) name = vi.FileDescription.Trim();
                else if (!string.IsNullOrWhiteSpace(vi.ProductName)) name = vi.ProductName.Trim();
            }
        }
        catch { /* erişim yok: dosya adı kalsın */ }
        Names[path] = name;
        return name;
    }

    /// <summary>.lnk dosyasının hedef exe yolunu döndürür (UWP kısayollarında boş olabilir).</summary>
    public static string ResolveShortcut(string lnk)
    {
        try
        {
            var link = (IShellLinkW)new ShellLinkComObject();
            ((IPersistFile)link).Load(lnk, 0);
            var sb = new StringBuilder(1024);
            link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
            return Environment.ExpandEnvironmentVariables(sb.ToString());
        }
        catch
        {
            return "";
        }
    }
}
