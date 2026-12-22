using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MacMode.Interop;

namespace MacMode.UI;

internal sealed record MenuEntry(string Title, Action? Action = null, string Shortcut = "", bool Enabled = true, bool Checked = false, bool Header = false)
{
    public static readonly MenuEntry Separator = new("-");
    public bool Selectable => !Header && Enabled && Action != null && this != Separator;
}

/// <summary>macOS açılır menüsü.</summary>
internal sealed class MacMenu : Popover
{
    private readonly List<(MenuEntry Entry, Border Row, List<TextBlock> Texts)> _rows = [];
    private int _selected = -1;
    /// <summary>Sol/sağ ok: menü çubuğunda komşu menüye geç.</summary>
    public Action<int>? Navigate { get; init; }

    private MacMenu() : base(13) { }

    public static void Show(MonitorInfo m, object owner, IEnumerable<MenuEntry> entries, int x, int y, bool alignRight = false, bool above = false, bool center = false, Action<int>? navigate = null)
    {
        Theme.Refresh(Engine.Current.Settings.Appearance);
        var menu = new MacMenu { Navigate = navigate };
        menu.Open(m, owner, menu.Build([.. entries]), x, y, alignRight, above, center);
    }

    private FrameworkElement Build(List<MenuEntry> entries)
    {
        var stack = new StackPanel { Margin = new Thickness(5), MinWidth = 170 };
        var marks = entries.Any(e => e.Checked);
        foreach (var e in entries)
        {
            if (e == MenuEntry.Separator)
            {
                stack.Children.Add(new Border { Height = 1, Background = Theme.Hairline, Margin = new Thickness(10, 5, 10, 5) });
                continue;
            }
            var brush = e.Header ? Theme.SubText : e.Enabled ? Theme.Text : Theme.Disabled;
            var title = Ui.Text(e.Title, e.Header ? 11.5 : 13, brush, e.Header ? FontWeights.SemiBold : null);
            if (e.Title.Length > 44) title.MaxWidth = 340; else title.TextTrimming = TextTrimming.None;
            var dock = new DockPanel { LastChildFill = true };
            if (marks)
            {
                var mark = Ui.Text(e.Checked ? "✓" : "", 12, brush);
                mark.Width = 16;
                dock.Children.Add(mark);
            }
            var texts = new List<TextBlock> { title };
            if (e.Shortcut.Length > 0)
            {
                var s = Ui.Text(e.Shortcut, 12.5, e.Enabled ? Theme.SubText : Theme.Disabled);
                s.Margin = new Thickness(34, 0, 0, 0);
                DockPanel.SetDock(s, Dock.Right);
                dock.Children.Add(s);
                texts.Add(s);
            }
            dock.Children.Add(title);
            var row = new HitBorder { Height = e.Header ? 21 : 25, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 0, 10, 0), Child = dock, Background = Brushes.Transparent };
            System.Windows.Automation.AutomationProperties.SetName(row, e.Title);
            var index = _rows.Count;
            row.MouseEnter += (_, _) => Select(index);
            row.MouseLeave += (_, _) => { if (_selected == index) Select(-1); };
            Ui.OnClick(row, () => Invoke(index));
            _rows.Add((e, row, texts));
            stack.Children.Add(row);
        }
        return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
    }

    private void Select(int i)
    {
        if (_selected >= 0) Paint(_selected, false);
        _selected = i >= 0 && _rows[i].Entry.Selectable ? i : -1;
        if (_selected >= 0) Paint(_selected, true);
    }

    private void Paint(int i, bool on)
    {
        var (_, row, texts) = _rows[i];
        row.Background = on ? Theme.Accent : Brushes.Transparent;
        for (var t = 0; t < texts.Count; t++) texts[t].Foreground = on ? Theme.White : t == 0 ? Theme.Text : Theme.SubText;
    }

    private async void Invoke(int i)
    {
        var e = _rows[i].Entry;
        if (!e.Selectable) return;
        // macOS'taki gibi seçilen satır bir kez yanıp söner
        Paint(i, false);
        await Task.Delay(45);
        Paint(i, true);
        await Task.Delay(45);
        CloseCurrent();
        e.Action!();
    }

    protected override void OnKey(int vk)
    {
        switch (vk)
        {
            case 0x26 or 0x28: // yukarı / aşağı
                var step = vk == 0x28 ? 1 : -1;
                var i = _selected;
                for (var n = 0; n < _rows.Count; n++)
                {
                    i = i < 0 ? (step > 0 ? 0 : _rows.Count - 1) : (i + step + _rows.Count) % _rows.Count;
                    if (_rows[i].Entry.Selectable) { Select(i); _rows[i].Row.BringIntoView(); break; }
                }
                break;
            case 0x25: Navigate?.Invoke(-1); break;
            case 0x27: Navigate?.Invoke(1); break;
            case 0x0D: if (_selected >= 0) Invoke(_selected); break;
            default: base.OnKey(vk); break;
        }
    }
}
