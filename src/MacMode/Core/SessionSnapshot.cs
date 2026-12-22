using System.Text.Json;

namespace MacMode.Core;

/// <summary>Mac Mode'un değiştirdiği her kalıcı ayarın ÖNCEKİ değeri. Değişiklikten önce diske yazılır.</summary>
public sealed class SessionSnapshot
{
    /// <summary>Oturumu başlatan süreç; bekçi yalnızca kendi izlediği oturumu geri alır.</summary>
    public int OwnerPid { get; set; }
    public int TaskbarState { get; set; }
    /// <summary>Çalışma alanı elle ayarlandıysa (yalnızca ana ekran kipi) önceki değeri: sol, üst, sağ, alt.</summary>
    public int[]? WorkArea { get; set; }
    /// <summary>true ise Mac Mode imleçleri değiştirmiştir.</summary>
    public bool Cursors { get; set; }
    public List<WindowMove> Windows { get; set; } = [];
    /// <summary>Menü çubuğu + Dock için ayrılan en büyük yükseklik (piksel).</summary>
    public int ReservedPixels { get; set; }
    public WallpaperSnapshot? Wallpaper { get; set; }
    public List<RegistryValue> Registry { get; set; } = [];

    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });

    public static SessionSnapshot? TryLoad(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<SessionSnapshot>(File.ReadAllText(path)) : null; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }
}

public sealed class WallpaperSnapshot
{
    public Dictionary<string, string> PerMonitor { get; set; } = [];
    public string Global { get; set; } = "";
    public int Position { get; set; }
    public uint BackgroundColor { get; set; }
    /// <summary>Özgün dosya sonradan silinmişse kullanılacak kopya.</summary>
    public string? BackupCopy { get; set; }
    public bool Slideshow { get; set; }
    public List<string> SlideshowItems { get; set; } = [];
    public uint SlideshowOptions { get; set; }
    public uint SlideshowTick { get; set; }
}

/// <summary>HKCU altındaki tek bir değerin yedeği.</summary>
public sealed class RegistryValue
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public bool KeyExisted { get; set; }
    public bool Existed { get; set; }
    public string? Text { get; set; }
    public int? Number { get; set; }
    public bool Expand { get; set; }
}
