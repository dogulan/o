namespace GlassShell.Core;

/// <summary>
/// Her arayüz modülü (Çentik, Dock, Widget'lar) bu sözleşmeyi uygular.
/// Start/Stop: ayarlardan aç/kapat. Suspend/Resume: oyun modu (tam ekran) uykusu.
/// Uykuda bir modül: pencerelerini gizler, tüm zamanlayıcılarını durdurur, sensör okumaz.
/// </summary>
public interface IModule
{
    string Id { get; }
    string DisplayName { get; }
    bool IsRunning { get; }

    /// <summary>Ayarlarda bu modül açık mı?</summary>
    bool IsEnabled(AppSettings settings);

    void Start();
    void Stop();
    void Suspend();
    void Resume();

    /// <summary>Tema veya modül ayarları değiştiğinde çağrılır (yalnızca çalışırken).</summary>
    void ApplySettings(AppSettings settings);

    /// <summary>
    /// Pencereleri baştan oluştur (cam efekti Ultra Performans ile bulanık arasında değişince
    /// pencere türü değişmek zorunda). Windows'a yapılan değişikliklere (görev çubuğu) dokunmaz.
    /// </summary>
    void Recreate();
}
