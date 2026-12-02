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
    private DockWindow? _window;
    private string _workAreaSignature = "";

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

        // Görev çubuğu ve yer ayırma Windows'un çalışma alanını değiştirir: simgeleri koru
        DesktopIcons.Snapshot();
        _status.Start();
        _tracker.SetPaused(false);
        _window = new DockWindow(_tracker, _media, _audio, _status, s);
        _window.Show();
        TaskbarController.Apply(s.TaskbarMode);
        _workAreaSignature = WorkAreaSignature(s);
        DesktopIcons.RestoreSoon();
    }

    public void Stop()
    {
        DesktopIcons.Snapshot();
        TaskbarController.Restore();
        _window?.Close();
        _window = null;
        _tracker.SetPaused(true);
        _status.Stop();
        DesktopIcons.RestoreSoon();
    }

    /// <summary>Çalışma alanını etkileyen Dock ayarları (değişirse masaüstü simgeleri korunur).</summary>
    private static string WorkAreaSignature(DockSettings d)
        => $"{d.TaskbarMode}|{d.ReserveSpace}|{d.Height}|{d.BottomMargin}|{d.MonitorIndex}";

    public void Suspend()
    {
        _tracker.SetPaused(true);
        _window?.SetSuspended(true);
    }

    public void Resume()
    {
        _tracker.SetPaused(false);
        _window?.SetSuspended(false);
    }

    public void ApplySettings(AppSettings s)
    {
        string sig = WorkAreaSignature(s.Dock);
        bool workAreaChanges = sig != _workAreaSignature;
        _workAreaSignature = sig;
        if (workAreaChanges) DesktopIcons.Snapshot();

        if (TaskbarController.CurrentMode != s.Dock.TaskbarMode)
            TaskbarController.Apply(s.Dock.TaskbarMode);
        _window?.ApplyLayout(s.Dock);
        if (workAreaChanges) DesktopIcons.RestoreSoon();
    }

    public void Recreate()
    {
        if (_window is null) return;
        DesktopIcons.Snapshot(); // eski pencerenin ayırdığı alan kalkıp yenisi gelecek
        _window.Close();
        _window = new DockWindow(_tracker, _media, _audio, _status, App.Settings.Current.Dock);
        _window.Show();
        if (App.Instance.Guard.IsSuspended) _window.SetSuspended(true);
        DesktopIcons.RestoreSoon();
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
