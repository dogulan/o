using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GlassShell.Core;
using GlassShell.Services;

namespace GlassShell.Modules.FloatingDock;

/// <summary>Yüzen Dock modülü: pencereyi, pencere izleyiciyi ve Windows görev çubuğu modunu yönetir.</summary>
public sealed class DockModule : IModule
{
    private readonly MediaService _media;
    private readonly AudioService _audio;
    private readonly SystemStatus _status;
    private readonly WindowTracker _tracker = new();
    private readonly TrayIconsService _trayIcons = new();
    private DockWindow? _window;

    public DockModule(MediaService media, AudioService audio, SystemStatus status)
    {
        _media = media;
        _audio = audio;
        _status = status;
    }

    public string Id => "dock";
    public string DisplayName => "Yüzen Dock";
    public bool IsRunning => _window is not null;

    public bool IsEnabled(AppSettings s) => s.Dock.Enabled;

    /// <summary>TrayHost'un shell hook mesajlarını izleyiciye ilet (yalnızca Dock çalışırken).</summary>
    public void OnShellHook(int code, IntPtr hwnd)
    {
        if (_window is not null) _tracker.OnShellHook(code, hwnd);
    }

    public void Start()
    {
        if (_window is not null) return;
        var s = App.Settings.Current.Dock;
        if (s.Pinned is null)
        {
            s.Pinned = ImportTaskbarPins();
            App.Settings.SaveNow();
        }

        _status.Start();
        _tracker.SetPaused(false);
        // Önce tepsi: başlarken Explorer'a "TaskbarCreated" yayınlıyor ve Explorer görev çubuğunu
        // yeniden gösterebiliyor. Görev çubuğunu ondan SONRA gizle (testte 1-2 sn görünüyordu).
        _trayIcons.Start(); // tepsi simgeleri artık bize gelir (Windows görev çubuğu gerekmez)
        TaskbarController.Apply(s.TaskbarMode);
        TaskbarController.EnforceSoon();
        _window = new DockWindow(_tracker, _media, _audio, _status, _trayIcons, s);
        _window.Show();
    }

    public void Stop()
    {
        // Sıra önemli: önce tepsiyi kapat (uygulamalar simgelerini Explorer'a geri ekler), sonra görev çubuğunu göster
        _trayIcons.Dispose();
        TaskbarController.Restore();
        _window?.Close();
        _window = null;
        _tracker.SetPaused(true);
        _status.Stop();
    }

    public void Suspend()
    {
        _tracker.SetPaused(true);
        _trayIcons.SetSuspended(true);
        _window?.SetSuspended(true);
    }

    public void Resume()
    {
        _tracker.SetPaused(false);
        _trayIcons.SetSuspended(false);
        _window?.SetSuspended(false);
    }

    public void ApplySettings(AppSettings s)
    {
        bool wantHidden = s.Dock.TaskbarMode != TaskbarMode.Untouched;
        if (TaskbarController.IsHidden != wantHidden)
            TaskbarController.Apply(s.Dock.TaskbarMode);
        _window?.ApplyLayout(s.Dock);

    }

    public void Recreate()
    {
        if (_window is null) return;
        _window.Close();
        _window = new DockWindow(_tracker, _media, _audio, _status, _trayIcons, App.Settings.Current.Dock);
        _window.Show();
        if (App.Instance.Guard.IsSuspended) _window.SetSuspended(true);
    }

    public void Reposition() => _window?.Reposition();

    public void OnExplorerRestarted()
    {
        TaskbarController.Reapply();
        _window?.OnExplorerRestarted();
    }

    /// <summary>Windows görev çubuğuna sabitlenmiş uygulamaları içe aktar (ilk açılışta bir kez).</summary>
    public static List<string> ImportTaskbarPins()
    {
        var list = new List<string>();
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            if (Directory.Exists(dir))
            {
                foreach (var lnk in Directory.GetFiles(dir, "*.lnk").OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase))
                {
                    // Dosya Gezgini Dock'ta zaten sabit
                    var target = IconCache.ResolveShortcut(lnk);
                    if (target.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(lnk);
                }
            }
            Log.Info($"Görev çubuğundan {list.Count} sabitlenmiş uygulama içe aktarıldı");
        }
        catch (Exception ex)
        {
            Log.Error("Görev çubuğu sabitlenenleri okunamadı", ex);
        }
        return list;
    }
}
