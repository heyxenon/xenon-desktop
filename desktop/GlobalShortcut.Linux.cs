using Tmds.DBus.Protocol;

namespace Xenon;

// On Linux, xenon first asks the desktop's GlobalShortcuts portal for the
// keys, which desktops such as KDE Plasma and GNOME 48 have. Without it, under
// X11, xenon grabs the keys from the X server itself. Wayland lets no app grab
// keys, so there a desktop without the portal can't give xenon the shortcut.
static partial class GlobalShortcut
{
    // The portal knows the shortcut by this id, and shows its description.
    const string id = "open-xenon";
    const string description = "Open xenon";

    const string notAllowed = "The desktop didn't allow the xenon shortcut.";
    const string unsupported = "This desktop doesn't let apps have a shortcut of their own. "
        + "To open xenon from anywhere, add a shortcut that runs xenon in the desktop's keyboard settings.";

    // Take ends with a problem, or null, once the portal or the X server has answered.
    static async Task<string?> Take(Action pressed)
    {
        try
        {
            if (await TakeFromPortal(pressed))
            {
                return null;
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or TimeoutException)
        {
            // The person said no in the desktop's dialog, or never answered it.
            return notAllowed;
        }
        if (Portal.OnWayland)
        {
            return unsupported;
        }
        return GrabFromX11(pressed);
    }

    // TakeFromPortal binds the shortcut through the portal, and says whether
    // the desktop has a portal with GlobalShortcuts. It binds on a D-Bus
    // connection of xenon's own, which it keeps open, since the portal drops
    // the shortcut when that connection closes. A bind that fails closes it.
    static async Task<bool> TakeFromPortal(Action pressed)
    {
        if (DBusAddress.Session == null)
        {
            return false;
        }
        var bus = new DBusConnection(DBusAddress.Session);
        try
        {
            await bus.ConnectAsync();
            await BindShortcut(bus, pressed);
            return true;
        }
        catch (DBusExceptionBase)
        {
            // There is no session bus or portal, or the portal has no GlobalShortcuts.
            bus.Dispose();
            return false;
        }
        catch
        {
            bus.Dispose();
            throw;
        }
    }

    // BindShortcut makes a portal session and binds the shortcut in it. The
    // desktop may show the person a dialog to confirm it or to pick other keys.
    static async Task BindShortcut(DBusConnection bus, Action pressed)
    {
        var portal = new DBus.GlobalShortcuts(bus, Portal.Name, Portal.Path);
        var created = await Portal.Request(bus, notAllowed, token => portal.CreateSessionAsync(new()
        {
            ["handle_token"] = token,
            ["session_handle_token"] = token,
        }));
        var session = new ObjectPath(created["session_handle"].GetString());

        // The portal sends Activated only to the app that owns the session.
        await portal.WatchActivatedAsync(activated =>
        {
            if (activated.ShortcutId == id)
            {
                pressed();
            }
        }, emitOnCapturedContext: false);

        var shortcut = (id, new Dictionary<string, VariantValue>
        {
            ["description"] = description,
            // Written as the XDG shortcuts specification writes keys.
            ["preferred_trigger"] = "ALT+SHIFT+space",
        });
        await Portal.Request(bus, notAllowed, token => portal.BindShortcutsAsync(session, [shortcut], "", new()
        {
            ["handle_token"] = token,
        }));
    }

    // GrabFromX11 grabs the keys from the X server, which sends them to xenon
    // wherever the focus is.
    static string? GrabFromX11(Action pressed)
    {
        try
        {
            return X11.GrabShortcut(pressed) ? null : taken;
        }
        catch (InvalidOperationException)
        {
            // There is no X server either.
            return unsupported;
        }
    }
}
