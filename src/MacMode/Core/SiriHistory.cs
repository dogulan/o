using System.Text.Encodings.Web;
using System.Text.Json;

namespace MacMode.Core;

public sealed class SiriMessage
{
    public bool Mine { get; set; }
    public string Text { get; set; } = "";
    public DateTime At { get; set; }
}

public sealed class SiriChat
{
    public string Title { get; set; } = "";
    public bool Pinned { get; set; }
    public DateTime Changed { get; set; }
    public List<SiriMessage> Messages { get; set; } = [];
}

/// <summary>Siri sohbetleri; yalnızca bu bilgisayarda (siri.json) durur.</summary>
public sealed class SiriHistory
{
    private const int MaxChats = 60, MaxMessages = 200;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public List<SiriChat> Chats { get; private set; } = [];

    /// <summary>Sabitlenenler önce, sonra en yeni.</summary>
    public IEnumerable<SiriChat> Ordered => Chats.OrderByDescending(c => c.Pinned).ThenByDescending(c => c.Changed);

    public void Add(SiriChat chat, bool mine, string text, DateTime at)
    {
        if (!Chats.Contains(chat)) Chats.Add(chat);
        if (chat.Title.Length == 0 && mine) chat.Title = text.Length > 60 ? text[..57].TrimEnd() + "…" : text;
        chat.Messages.Add(new SiriMessage { Mine = mine, Text = text, At = at });
        if (chat.Messages.Count > MaxMessages) chat.Messages.RemoveRange(0, chat.Messages.Count - MaxMessages);
        chat.Changed = at;
        // Sınır aşılınca en eski sabitlenmemiş sohbet düşer
        while (Chats.Count > MaxChats && Chats.Where(c => !c.Pinned && c != chat).MinBy(c => c.Changed) is { } old) Chats.Remove(old);
    }

    public string ToJson() => JsonSerializer.Serialize(Chats, Options);

    public static SiriHistory Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<List<SiriChat>>(File.ReadAllText(path), Options) is { } l)
            {
                l.RemoveAll(c => c?.Messages == null || c.Messages.Count == 0);
                l.ForEach(c => c.Messages.RemoveAll(m => m?.Text == null));
                l.ForEach(c => c.Title ??= "");
                return new SiriHistory { Chats = l };
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new SiriHistory();
    }

    public void Save(string path) => AtomicFile.Write(path, ToJson());
}

/// <summary>Takvim uygulamalarının açtığı tek etkinlikli iCalendar dosyası (RFC 5545).</summary>
public static class CalendarFile
{
    public static string Make(string title, DateTime start, bool allDay, string uid, DateTime stampUtc)
    {
        static string Escape(string s) => s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r", "").Replace("\n", "\\n");
        var when = allDay
            ? $"DTSTART;VALUE=DATE:{start:yyyyMMdd}\r\nDTEND;VALUE=DATE:{start.AddDays(1):yyyyMMdd}\r\n"
            : $"DTSTART:{start:yyyyMMdd'T'HHmmss}\r\nDTEND:{start.AddHours(1):yyyyMMdd'T'HHmmss}\r\n"; // yerel saat
        return "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Mac Mode//TR\r\nBEGIN:VEVENT\r\n" +
            $"UID:{uid}\r\nDTSTAMP:{stampUtc:yyyyMMdd'T'HHmmss'Z'}\r\n{when}SUMMARY:{Escape(title)}\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
    }
}
