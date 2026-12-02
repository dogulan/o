using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Windows.Input;
using GlassShell.Core;
using GlassShell.Interop;
using ManagedShell;
using ManagedShell.WindowsTray;
using MsNotifyIcon = ManagedShell.WindowsTray.NotifyIcon;

namespace GlassShell.Services;

/// <summary>
/// Kendi sistem tepsimiz. Uygulamaların (Discord, Steam, NVIDIA...) tepsi simgelerini, Windows
/// görev çubuğunu hiç göstermeden Dock'ta göstermek için ManagedShell'in tepsi servisini kullanır:
/// kendi "Shell_TrayWnd" penceremizi açarız, uygulamalar Shell_NotifyIcon çağrılarını bize gönderir
/// (biz de Explorer'a iletiriz). RetroBar'ın Windows 11'de kullandığı yöntemdir.
///
/// Kapatılınca uygulamalara "TaskbarCreated" yayınlanır ve simgeler Explorer'a geri döner.
/// </summary>
public sealed class TrayIconsService : IDisposable
{
    // Dock'ta zaten kendi ağ / ses / pil düğmelerimiz var; Windows'un bu sistem simgelerini tekrar gösterme.
    private static readonly HashSet<string> OwnSystemIcons = new(StringComparer.OrdinalIgnoreCase)
    {
        NotificationArea.NETWORK_GUID,
        NotificationArea.VOLUME_GUID,
        NotificationArea.POWER_GUID,
    };

    private ShellManager? _shell;

    public bool IsRunning => _shell is not null;

    /// <summary>Simge listesi veya bir simgenin görüntüsü/başlığı değişti.</summary>
    public event Action? Changed;

    public void Start()
    {
        if (_shell is not null) return;
        try
        {
            var config = ShellManager.DefaultShellConfig;
            // Açık pencereleri kendi WindowTracker'ımız izliyor; görev servisi oluşturulur ama BAŞLATILMAZ.
            // (Görev servisi hiç yoksa ManagedShell'in FullScreenHelper'ı 100 ms'de bir tarama yapan bir
            // zamanlayıcı kuruyor; servis var olunca olay tabanlı moda geçiyor ve zamanlayıcı kurulmuyor.)
            config.EnableTasksService = true;
            config.AutoStartTasksService = false;
            config.EnableTrayService = true;
            config.AutoStartTrayService = true;
            _shell = new ShellManager(config);

            var area = _shell.NotificationArea;
            if (area is null || area.IsFailed)
            {
                Log.Error("Sistem tepsisi başlatılamadı (ManagedShell)");
                return;
            }
            area.TrayIcons.CollectionChanged += (_, e) =>
            {
                if (e.NewItems is not null)
                    foreach (MsNotifyIcon i in e.NewItems) i.PropertyChanged += (_, _) => Changed?.Invoke();
                Changed?.Invoke();
            };
            foreach (var i in area.TrayIcons) i.PropertyChanged += (_, _) => Changed?.Invoke();
            Log.Info("Sistem tepsisi başlatıldı");
        }
        catch (Exception ex)
        {
            Log.Error("Sistem tepsisi başlatılamadı", ex);
            Dispose();
        }
    }

    /// <summary>Gösterilecek simgeler (gizli olanlar ve Dock'un kendi sistem simgeleri hariç).</summary>
    public IReadOnlyList<MsNotifyIcon> Icons
    {
        get
        {
            var area = _shell?.NotificationArea;
            if (area is null) return Array.Empty<MsNotifyIcon>();
            return area.TrayIcons
                .Where(i => !i.IsHidden && i.Icon is not null && !OwnSystemIcons.Contains(i.GUID.ToString()))
                .ToList();
        }
    }

    /// <summary>
    /// Tıklamayı simgenin sahibi uygulamaya ilet (Windows görev çubuğunun yaptığı gibi).
    /// Uygulama kendi menüsünü/penceresini imlecin olduğu yerde açar.
    /// </summary>
    public static void Click(MsNotifyIcon icon, MouseButton button)
    {
        try
        {
            Native.GetCursorPos(out var pt);
            uint mouse = (uint)((pt.Y & 0xFFFF) << 16 | (pt.X & 0xFFFF));
            int dbl = (int)GetDoubleClickTime();
            icon.IconMouseDown(button, mouse, dbl);
            icon.IconMouseUp(button, mouse, dbl);
        }
        catch (Exception ex)
        {
            Log.Error($"Tepsi simgesine tıklanamadı: {icon.Title}", ex);
        }
    }

    /// <summary>Oyun modunda tepsinin 100 ms'lik z-sırası denetimini durdur (ManagedShell'de internal).</summary>
    public void SetSuspended(bool suspended)
    {
        var tray = _shell?.TrayService;
        if (tray is null) return;
        try
        {
            typeof(TrayService).GetMethod(suspended ? "Suspend" : "Resume", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(tray, null);
        }
        catch (Exception ex)
        {
            Log.Error("Tepsi uyku/uyanma", ex);
        }
    }

    public void Dispose()
    {
        try { _shell?.Dispose(); }
        catch (Exception ex) { Log.Error("Sistem tepsisi kapatılamadı", ex); }
        _shell = null;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();
}
