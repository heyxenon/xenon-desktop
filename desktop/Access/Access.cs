using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
#if !WINDOWS
using Tmds.DBus.Protocol;
using Xenon.DBus;
#endif

namespace Xenon;

// Access is something a tool needs that the person grants outside xenon.
// Missing is the sentence the model relays when it isn't granted; Settings
// is the page that grants it, where there is one.
sealed record Access(Func<Task<bool>> Granted, string Missing, string? Settings = null)
{
    // Ask opens the settings that grant it when xenon is in front, or posts a
    // notification when it isn't, and returns what to tell the person.
    public async Task<string> Ask()
    {
        if (XenonInFront())
        {
            OpenSettings();
        }
        else
        {
            await Notify(Missing);
        }
        return Missing;
    }

    // XenonInFront is whether one of xenon's windows is active. Xenon can run with none open.
    static bool XenonInFront()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return false;
        }
        return desktop.Windows.Any(window => window.IsActive);
    }

    void OpenSettings()
    {
        if (Settings == null)
        {
            return;
        }
        var page = new ProcessStartInfo(Settings) { UseShellExecute = true };
        Process.Start(page)?.Dispose();
    }

#if WINDOWS
    // Only Linux has access to miss so far, so Windows has no notification route yet.
    static Task Notify(string text) => Task.CompletedTask;
#else
    // Notify posts a plain desktop notification.
    static async Task Notify(string text)
    {
        var service = new DBusService(DBusConnection.Session, "org.freedesktop.Notifications");
        var notifications = service.CreateNotifications("/org/freedesktop/Notifications");
        try
        {
            // A new notification (0), no icon, no actions or hints, and the server's usual timeout (-1).
            await notifications.NotifyAsync("Xenon", 0, "", "xenon needs access", text, [], [], -1);
        }
        catch (DBusExceptionBase)
        {
            // No notification server; the model still relays the sentence.
        }
    }
#endif
}
