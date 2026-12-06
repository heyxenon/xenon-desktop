using Avalonia.Controls.ApplicationLifetimes;
#if !WINDOWS
using Tmds.DBus.Protocol;
using Xenon.DBus;
#endif

namespace Xenon;

// Access is something a tool needs that the person grants outside xenon.
// What names it for the model and Go; Title asks the person for it; Granted
// never asks; Ask opens what grants it.
sealed record Access(string What, string Title, Func<Task<bool>> Granted, Func<Task> Ask)
{
    // Apps show their elements to the screen tools only while the desktop's accessibility is on.
    public static readonly Access Accessibility = new("accessibility", Words.Permissions.TurnOnReadWindows, Readable, Desktop.TurnOnReading);

    // On Wayland, the person allows xenon to drive the mouse and keyboard and
    // to see the screen, both in one dialog of the desktop's own; elsewhere
    // this is always granted.
    public static readonly Access RemoteDesktop = new("screen and input", Words.Permissions.TurnOnClickAndType, () => Task.FromResult(Input.AllowedNow), Input.Allowed);

    static readonly Access[] all = [Accessibility, RemoteDesktop];

    public static Access? Named(string? what) => all.FirstOrDefault(access => access.What == what);

    // A desktop with no accessibility service counts as off.
    static async Task<bool> Readable()
    {
        try
        {
            return await Desktop.Readable();
        }
        catch (Exception)
        {
            return false;
        }
    }

    // The card shows in xenon's windows, so a notification leads there when none is in front.
    public async Task NotifyIfAway()
    {
        if (!XenonInFront())
        {
            await Notify(Title);
        }
    }

    // XenonInFront is whether one of xenon's windows is active. Xenon can run with none open.
    static bool XenonInFront()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return false;
        }
        return desktop.Windows.Any(window => window.IsActive);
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
            await notifications.NotifyAsync(Words.App.Name, 0, "", Words.Access.NeedsOk, text, [], [], -1);
        }
        catch (DBusExceptionBase)
        {
            // No notification server; the card still waits in xenon's window.
        }
    }
#endif
}
