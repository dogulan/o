using System;
using System.Collections.Generic;
using System.Windows;

namespace GlassShell.Services;

/// <summary>
/// Son kopyalanan metinleri tutar (yalnızca bellekte, diske yazılmaz).
/// Windows pano değişince haber verir (AddClipboardFormatListener) — yoklama yok.
/// </summary>
public sealed class ClipboardHistory
{
    public const int MaxItems = 12;
    private readonly List<string> _items = new();

    public IReadOnlyList<string> Items => _items;
    public event Action? Changed;

    /// <summary>Gizli tepsi penceresi WM_CLIPBOARDUPDATE aldığında çağırır.</summary>
    public void OnClipboardUpdate()
    {
        string? text = null;
        for (int attempt = 0; attempt < 3 && text is null; attempt++)
        {
            try
            {
                if (!Clipboard.ContainsText()) return;
                text = Clipboard.GetText();
            }
            catch
            {
                // pano başka bir uygulama tarafından kilitli olabilir
                System.Threading.Thread.Sleep(20);
            }
        }
        if (string.IsNullOrWhiteSpace(text)) return;
        if (text.Length > 4000) text = text[..4000];

        _items.Remove(text);
        _items.Insert(0, text);
        if (_items.Count > MaxItems) _items.RemoveRange(MaxItems, _items.Count - MaxItems);
        Changed?.Invoke();
    }

    public void CopyBack(string text)
    {
        try
        {
            _items.Remove(text);
            _items.Insert(0, text);
            Clipboard.SetText(text);
            Changed?.Invoke();
        }
        catch { }
    }

    public void Clear()
    {
        _items.Clear();
        Changed?.Invoke();
    }
}
