using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using GlassShell.Core;
using GlassShell.Services;
using GlassShell.UI;

namespace GlassShell.Modules.Notch;

/// <summary>Çentiğin "Araçlar / Pano" sekmesi: hızlı araçlar + son kopyalanan metinler.</summary>
public sealed class ToolsPanel : Grid
{
    private readonly ClipboardHistory _clip;
    private readonly StackPanel _list;
    private readonly TextBlock _emptyText;
    private bool _dirty = true;
    private bool _active;

    public ToolsPanel(ClipboardHistory clip)
    {
        _clip = clip;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(156) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // ------------- hızlı araçlar (2x2)
        var tools = new UniformGrid2x2();
        tools.Add(Tile(Glyph.ScreenClip, "Ekran alıntısı", () => Launch("ms-screenclip:")));
        tools.Add(Tile(Glyph.Calculator, "Hesap mak.", () => Launch("calc.exe")));
        tools.Add(Tile(Glyph.Folder, "Dosyalar", () => Launch("explorer.exe")));
        tools.Add(Tile(Glyph.TaskManager, "Görev yön.", () => Launch("taskmgr.exe")));
        Children.Add(tools);

        // ------------- pano geçmişi
        var right = new Grid();
        Grid.SetColumn(right, 2);
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new DockPanel { LastChildFill = true, Margin = new Thickness(2, 0, 0, 4) };
        var clear = Ui.IconButton(Glyph.Delete, "Geçmişi temizle", _clip.Clear);
        clear.Width = clear.Height = 24;
        clear.FontSize = 12;
        DockPanel.SetDock(clear, Dock.Right);
        header.Children.Add(clear);
        header.Children.Add(Ui.Text("Pano geçmişi", 12, FontWeights.SemiBold, "Glass.FgDim"));
        right.Children.Add(header);

        _list = new StackPanel();
        var scroll = new ScrollViewer
        {
            Content = _list,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        Grid.SetRow(scroll, 1);
        right.Children.Add(scroll);

        _emptyText = Ui.Text("Kopyaladığınız metinler burada görünür.\nTıklayınca tekrar panoya alınır.", 11.5, null, "Glass.FgFaint");
        _emptyText.TextWrapping = TextWrapping.Wrap;
        _emptyText.Margin = new Thickness(2, 6, 0, 0);
        _emptyText.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetRow(_emptyText, 1);
        right.Children.Add(_emptyText);

        Children.Add(right);

        _clip.Changed += () => { _dirty = true; if (_active) Rebuild(); };
    }

    public void SetActive(bool active)
    {
        _active = active;
        if (active && _dirty) Rebuild();
    }

    private void Rebuild()
    {
        _dirty = false;
        _list.Children.Clear();
        foreach (var item in _clip.Items)
        {
            string text = item;
            string oneLine = text.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
            if (oneLine.Length > 120) oneLine = oneLine[..120] + "…";
            var tb = Ui.Text(oneLine, 12.5);
            var b = new Button { Content = tb, Style = Ui.Style("RowButton"), ToolTip = text.Length > 400 ? text[..400] + "…" : text };
            b.Padding = new Thickness(8, 5, 8, 5);
            b.Click += (_, _) => _clip.CopyBack(text);
            _list.Children.Add(b);
        }
        _emptyText.Visibility = _clip.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static Button Tile(string glyph, string label, Action onClick)
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(Ui.Icon(glyph, 18));
        var t = Ui.Text(label, 11, null, "Glass.FgDim");
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(0, 6, 0, 0);
        sp.Children.Add(t);
        var b = new Button { Content = sp, Style = Ui.Style("RowButton"), Margin = new Thickness(0, 0, 6, 6) };
        b.HorizontalContentAlignment = HorizontalAlignment.Center;
        b.SetResourceReference(BackgroundProperty, "Glass.Hover");
        b.Click += (_, _) => onClick();
        return b;
    }

    public static void Launch(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Error($"Başlatılamadı: {target}", ex); }
    }

    /// <summary>Eşit 2x2 ızgara.</summary>
    private sealed class UniformGrid2x2 : System.Windows.Controls.Primitives.UniformGrid
    {
        public UniformGrid2x2() { Rows = 2; Columns = 2; }
        public void Add(UIElement e) => Children.Add(e);
    }
}
