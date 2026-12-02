using System;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace GlassShell.Core;

/// <summary>Ayarları yükler, kaydeder ve değişiklikleri modüllere duyurur.</summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly DispatcherTimer _saveTimer;

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GlassShell");

    public static string FilePath { get; } = Path.Combine(Folder, "settings.json");

    public AppSettings Current { get; private set; } = new();

    /// <summary>İlk çalıştırma mı (ayar dosyası yoktu)?</summary>
    public bool IsFirstRun { get; private set; }

    /// <summary>Herhangi bir ayar değiştiğinde (UI thread üzerinde) tetiklenir.</summary>
    public event Action<AppSettings>? Changed;

    public SettingsService()
    {
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveNow(); };
    }

    public void Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                Current = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                Migrate(Current);
            }
            else
            {
                IsFirstRun = true;
                Current = new AppSettings();
                SaveNow();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Ayarlar okunamadı, varsayılanlar kullanılıyor", ex);
            Current = new AppSettings();
        }
    }

    /// <summary>Eski sürümlerin ayar dosyalarını güncelle.</summary>
    private void Migrate(AppSettings s)
    {
        if (s.Version < 2)
        {
            // v0.1'de Dock henüz yoktu ve "kapalı" kaydedilmişti; yeni varsayılanlarla aç.
            s.Dock = new DockSettings();
        }
        if (s.Dock.TaskbarMode == TaskbarMode.AutoHide)
        {
            // v0.2: otomatik gizlenen Windows görev çubuğu fare alta gidince Dock'un üstüne çıkıyordu.
            s.Dock.TaskbarMode = TaskbarMode.Hidden;
        }
        s.Dock.ReserveSpace = false;
        if (s.Version != AppSettings.CurrentVersion)
        {
            s.Version = AppSettings.CurrentVersion;
            SaveNow();
        }
    }

    /// <summary>Ayarı değiştir, kaydı geciktirerek yap (slider sürüklerken diske yüzlerce kez yazmamak için).</summary>
    public void Update(Action<AppSettings> change)
    {
        change(Current);
        Changed?.Invoke(Current);
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void ResetToDefaults()
    {
        Current = new AppSettings();
        Changed?.Invoke(Current);
        SaveNow();
    }

    public void SaveNow()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, JsonOptions));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error("Ayarlar kaydedilemedi", ex);
        }
    }

    public void Flush()
    {
        if (_saveTimer.IsEnabled)
        {
            _saveTimer.Stop();
            SaveNow();
        }
    }
}
