using System;
using System.Windows;
using System.Windows.Controls;
using GlassShell.Services;
using GlassShell.UI;

namespace GlassShell.Modules.Notch;

/// <summary>Çentiğin "Ses" sekmesi: ana ses düzeyi ve çıkış cihazı (hoparlör / kulaklık) seçici.</summary>
public sealed class AudioPanel : Grid
{
    private readonly AudioService _audio;
    private readonly Slider _volume;
    private readonly TextBlock _percent;
    private readonly Button _mute;
    private readonly StackPanel _devices;
    private bool _programmatic;

    public AudioPanel(AudioService audio)
    {
        _audio = audio;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // ------------- ses düzeyi
        var vol = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        vol.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        vol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        vol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        _mute = Ui.IconButton(Glyph.Volume, "Sesi kapat / aç", ToggleMute);
        vol.Children.Add(_mute);
        _volume = Ui.Slider(0, 100, 50);
        _volume.Margin = new Thickness(8, 0, 8, 0);
        _volume.ValueChanged += (_, e) =>
        {
            _percent!.Text = $"%{(int)Math.Round(e.NewValue)}";
            if (_programmatic) return;
            _audio.SetVolume((float)(e.NewValue / 100.0));
            _mute.Content = Glyph.Volume;
        };
        Grid.SetColumn(_volume, 1);
        vol.Children.Add(_volume);
        _percent = Ui.Text("%50", 12.5, FontWeights.SemiBold, "Glass.FgDim");
        _percent.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(_percent, 2);
        vol.Children.Add(_percent);
        Children.Add(vol);

        var header = Ui.Text("Ses çıkışı", 12, FontWeights.SemiBold, "Glass.FgDim");
        header.Margin = new Thickness(4, 0, 0, 4);
        Grid.SetRow(header, 1);
        Children.Add(header);

        _devices = new StackPanel();
        var scroll = new ScrollViewer
        {
            Content = _devices,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        Grid.SetRow(scroll, 2);
        Children.Add(scroll);
    }

    private void ToggleMute()
    {
        bool m = !_audio.GetMute();
        _audio.SetMute(m);
        _mute.Content = m ? Glyph.Mute : Glyph.Volume;
    }

    public void SetActive(bool active)
    {
        if (!active) return;
        float v = _audio.GetVolume();
        _programmatic = true;
        _volume.IsEnabled = v >= 0;
        _volume.Value = Math.Max(0, v) * 100;
        _programmatic = false;
        _mute.Content = _audio.GetMute() ? Glyph.Mute : Glyph.Volume;
        RebuildDevices();
    }

    private void RebuildDevices()
    {
        _devices.Children.Clear();
        var list = _audio.GetOutputDevices();
        if (list.Count == 0)
        {
            _devices.Children.Add(Ui.Text("Etkin ses çıkışı bulunamadı", 12, null, "Glass.FgFaint"));
            return;
        }

        foreach (var d in list)
        {
            var row = new DockPanel();
            var check = Ui.Icon(d.IsDefault ? Glyph.Check : "", 12, "Glass.Accent");
            check.Width = 18;
            DockPanel.SetDock(check, Dock.Right);
            row.Children.Add(check);
            var icon = Ui.Icon(LooksLikeHeadphones(d.Name) ? Glyph.Headphone : Glyph.Speaker, 14, d.IsDefault ? "Glass.Accent" : "Glass.FgDim");
            icon.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(Ui.Text(d.Name, 12.5, d.IsDefault ? FontWeights.SemiBold : FontWeights.Normal));

            var b = new Button { Content = row, Style = Ui.Style("RowButton") };
            string id = d.Id;
            b.Click += (_, _) =>
            {
                if (_audio.SetDefaultDevice(id)) SetActive(true);
            };
            _devices.Children.Add(b);
        }
    }

    private static bool LooksLikeHeadphones(string name)
    {
        var n = name.ToLowerInvariant();
        return n.Contains("headphone") || n.Contains("headset") || n.Contains("kulaklık") || n.Contains("earbud")
               || n.Contains("airpods") || n.Contains("buds") || n.Contains("hands-free");
    }
}
