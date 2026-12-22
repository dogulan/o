using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using MacMode.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace MacMode.Sys;

/// <summary>Windows'un yerleşik metin tanıması (OCR). İnternet kullanmaz; dil paketleri kullanıcının Windows'unda yüklü olanlardır.</summary>
internal static class ScreenText
{
    /// <returns>null = bu Windows'ta metin tanıma yok; boş = metin bulunamadı</returns>
    public static async Task<string?> ReadAsync(byte[] bgra, int w, int h)
    {
        try
        {
            if (OcrEngine.TryCreateFromUserProfileLanguages() is not { } engine) return null;
            if (w > OcrEngine.MaxImageDimension || h > OcrEngine.MaxImageDimension) return null;
            using var bmp = SoftwareBitmap.CreateCopyFromBuffer(bgra.AsBuffer(), BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Ignore);
            var r = await engine.RecognizeAsync(bmp);
            var b = new StringBuilder();
            foreach (var line in r.Lines) b.AppendLine(line.Text);
            return b.ToString().Trim();
        }
        catch (Exception e) { Log.Error("Metin tanıma", e); return null; }
    }
}
