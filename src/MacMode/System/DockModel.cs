using MacMode.Core;
using MacMode.UI;

namespace MacMode.Sys;

internal enum DockKind { Finder, Launchpad, Browser, Settings, App, Separator, Downloads, Trash }

internal sealed class DockItem(string key, DockKind kind, string name, AppEntry? entry)
{
    public string Key { get; } = key;
    public DockKind Kind { get; } = kind;
    public string Name { get; set; } = name;
    public AppEntry? Entry { get; } = entry;
    public bool Pinned { get; set; }
    public List<AppWindow> Windows { get; } = [];
    public bool Running => Windows.Count > 0;
    public bool IsApp => Kind is not (DockKind.Separator or DockKind.Trash or DockKind.Launchpad or DockKind.Downloads);
}

/// <summary>Dock içeriği: sabitlenenler + çalışanlar | İndirilenler, Çöp. Tüm monitörlerdeki Dock'lar aynı modeli gösterir.</summary>
internal sealed class DockModel
{
    private const string SettingsAumid = "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel";
    private readonly Settings _settings;
    private readonly AppIndex _index;
    private readonly WindowTracker _tracker;
    private readonly string? _browser = AppIndex.DefaultBrowser();
    private readonly List<string> _runningOrder = [];

    public IReadOnlyList<DockItem> Items { get; private set; } = [];
    public event Action? Changed;

    public DockModel(Settings settings, AppIndex index, WindowTracker tracker)
    {
        (_settings, _index, _tracker) = (settings, index, tracker);
        tracker.WindowsChanged += Update;
    }

    /// <summary>İlk açılışta Dock'a konacak uygulamalar; yalnızca yüklü olanlar eklenir.</summary>
    private static readonly string[] Preferred =
    [
        "microsoft.outlookforwindows", "whatsapp", "discord", "microsoft.windows.photos", "microsoft.windowscalendar", "microsoft.windowsnotepad", "notepad.exe",
        "spotify", "microsoft.zunemusic", "visualstudiocode", "steam", "microsoft.windowsterminal", "microsoft.windowsstore",
    ];

    /// <summary>Uygulama dizini hazır olduğunda çağrılır.</summary>
    public void EnsureDefaults(Action save)
    {
        if (_settings.DockPinned != null || _index.All.Count == 0) { Update(); return; }
        var pins = new List<string> { "finder", "launchpad", "browser" };
        foreach (var p in Preferred)
        {
            // Adı tam uyan önce gelir: "steam" araması "Steam Support Center" kısayolunu değil Steam'i bulmalı
            var hit = _index.All.OrderByDescending(a => a.Folded == p).FirstOrDefault(a => a.Id.Contains(p, StringComparison.OrdinalIgnoreCase) || a.Exe?.EndsWith("\\" + p, StringComparison.OrdinalIgnoreCase) == true
                || a.Exe?.EndsWith("\\" + p + ".exe", StringComparison.OrdinalIgnoreCase) == true);
            if (hit != null && !pins.Contains(hit.Id) && !pins.Any(x => _index.ById(x)?.Name == hit.Name)) pins.Add(hit.Id);
        }
        pins.Add("settings");
        _settings.DockPinned = pins;
        save();
        Update();
    }

    private DockItem? Pin(string id) => id switch
    {
        "finder" => new(id, DockKind.Finder, "Finder", null),
        "launchpad" => new(id, DockKind.Launchpad, "Launchpad", null),
        "browser" => new(id, DockKind.Browser, _browser == null ? "Tarayıcı" : WindowTracker.FriendlyName(_browser), _browser == null ? null : _index.ForWindow(null, _browser) ?? AppIndex.FromFile(_browser)),
        "settings" => new(id, DockKind.Settings, "Sistem Ayarları", null),
        _ => _index.ById(id) is { } e ? new(id, DockKind.App, NameOf(e), e) : null,
    };

    /// <summary>Menü çubuğundakiyle aynı ad görünsün ("Notepad" değil "Notlar").</summary>
    private static string NameOf(AppEntry e) => IconService.ArtFor(e.Aumid, e.Exe) == "notes" && !e.Folded.Contains("sticky") ? "Notlar" : e.Name;

    public void Update()
    {
        var pins = (_settings.DockPinned ?? ["finder", "launchpad", "browser", "settings"]).Distinct().Select(Pin).OfType<DockItem>().ToList();
        pins.ForEach(p => p.Pinned = true);
        var extra = new Dictionary<string, DockItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in _tracker.Windows)
        {
            var item = pins.FirstOrDefault(p => Owns(p, w));
            if (item == null)
            {
                var entry = _index.ForWindow(w.Aumid, w.Path) ?? (w.Path.Length > 0 ? AppIndex.FromFile(w.Path, WindowTracker.FriendlyName(w.Path)) : null);
                if (entry == null) continue;
                if (!extra.TryGetValue(entry.Id, out item)) extra[entry.Id] = item = new(entry.Id, DockKind.App, NameOf(entry), entry);
            }
            item.Windows.Add(w);
        }
        // Çalışan (sabitlenmemiş) uygulamalar açılış sırasını korur; odak değişince yer değiştirmezler
        _runningOrder.RemoveAll(k => !extra.ContainsKey(k));
        _runningOrder.AddRange(extra.Keys.Where(k => !_runningOrder.Contains(k, StringComparer.OrdinalIgnoreCase)));

        List<DockItem> items = [.. pins, .. _runningOrder.Select(k => extra[k])];
        items.Add(new("|", DockKind.Separator, "", null));
        items.Add(new("downloads", DockKind.Downloads, "İndirilenler", null));
        items.Add(new("trash", DockKind.Trash, "Çöp Sepeti", null));
        Items = items;
        Changed?.Invoke();
    }

    private bool Owns(DockItem p, AppWindow w) => p.Kind switch
    {
        DockKind.Finder => w.Path.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase),
        DockKind.Browser => _browser != null && w.Path.Equals(_browser, StringComparison.OrdinalIgnoreCase) && !IsWebApp(w),
        DockKind.Settings => string.Equals(w.Aumid, SettingsAumid, StringComparison.OrdinalIgnoreCase) || w.Path.EndsWith("\\SystemSettings.exe", StringComparison.OrdinalIgnoreCase),
        DockKind.App => p.Entry is { } e && (Same(e.Aumid, w.Aumid) || (e.Exe != null ? Same(e.Exe, w.Path) && !IsWebApp(w) : _index.ForWindow(w.Aumid, w.Path)?.Id == e.Id)),
        _ => false,
    };

    /// <summary>Tarayıcıya kurulu web uygulamaları (PWA) tarayıcıdan ayrı gösterilir.</summary>
    private bool IsWebApp(AppWindow w) => w.Aumid != null && _index.ForWindow(w.Aumid, "") is { Exe: null };

    private static bool Same(string? a, string? b) => a != null && a.Equals(b, StringComparison.OrdinalIgnoreCase);

    public void SetPinned(DockItem item, bool pinned)
    {
        var list = _settings.DockPinned ??= ["finder", "launchpad", "browser", "settings"];
        if (pinned && !list.Contains(item.Key)) list.Add(item.Key);
        else if (!pinned) list.Remove(item.Key);
        Update();
    }

    public void PinEntry(AppEntry e) => SetPinned(new DockItem(e.Id, DockKind.App, e.Name, e), true);

    public void Move(string key, int index)
    {
        if (_settings.DockPinned is not { } list || !list.Remove(key)) return;
        list.Insert(Math.Clamp(index, 0, list.Count), key);
        Update();
    }

    public void Launch(DockItem i)
    {
        switch (i.Kind)
        {
            case DockKind.Finder: Power.Open("explorer.exe"); break;
            case DockKind.Settings: Power.Open("ms-settings:"); break;
            case DockKind.Browser when i.Entry == null: Power.Open("https://www.google.com"); break;
            case DockKind.Downloads: Power.Open(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")); break;
            case DockKind.Trash: RecycleBin.Open(); break;
            default: if (i.Entry != null) AppIndex.Launch(i.Entry); break;
        }
    }

    public void Dispose() => _tracker.WindowsChanged -= Update;
}
