using System;
using System.Threading;

namespace GlassShell;

public static class Program
{
    private const string MutexName = @"Local\GlassShell.SingleInstance";
    private const string ShowSettingsEventName = @"Local\GlassShell.ShowSettings";

    [STAThread]
    public static int Main(string[] args)
    {
        // Tek kopya: GlassShell zaten çalışıyorsa, ona "ayarları aç" sinyali gönder ve çık.
        // Böylece masaüstündeki kısayola tıklamak her zaman ayarlar penceresini açar.
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            try
            {
                using var ev = EventWaitHandle.OpenExisting(ShowSettingsEventName);
                ev.Set();
            }
            catch
            {
                // diğer kopya henüz olayı oluşturmamış olabilir; sessizce çık
            }
            return 0;
        }

        using var showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName);
        var app = new App(args, showSettings);
        return app.Run();
    }
}
