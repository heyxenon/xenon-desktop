using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// RemoteSession is xenon's one RemoteDesktop portal session, through which
// Wayland lets it drive the mouse and keyboard and see the screen it shares.
// The person allows it once in the desktop's dialog. A newer portal then gives
// a restore token that xenon keeps, so the next session starts without asking.
static class RemoteSession
{
    // The portal's numbers for what xenon asks for.
    const uint keyboard = 1;
    const uint pointer = 2;
    const uint monitor = 1;
    const uint rememberUntilRevoked = 2;

    static readonly string tokenFile = Path.Combine(Node.Home, "remote-desktop.token");

    // Session is a started session, on a D-Bus connection of its own. Input
    // goes to, and pictures come from, the screen it shares: its PipeWire
    // node Stream, which is Screen on the desktop.
    public record Session(DBusConnection Bus, RemoteDesktop RemoteDesktop, ScreenCast ScreenCast, ObjectPath Path, uint Stream, Box Screen);

    static Task<Session>? starting;
    static readonly Lock startingLock = new();

    // SharedScreen is where the screen xenon shares is on the desktop. Input
    // places on it are the ones that reach apps, so on Wayland the tools take
    // their places across it.
    public static async Task<Box> SharedScreen()
    {
        var session = await Started();
        return session.Screen;
    }

    // Use makes one call on the session. A call that fails because the session
    // has ended, as when the person stops it from the desktop, closes it, so
    // the next call starts a new one.
    public static async Task<T> Use<T>(Func<Session, Task<T>> call)
    {
        var session = await Started();
        try
        {
            return await call(session);
        }
        catch (DBusExceptionBase)
        {
            lock (startingLock)
            {
                starting = null;
            }
            session.Bus.Dispose();
            throw;
        }
    }

    // Use makes a call that returns nothing; it reuses Use<T>, returning true
    // only to have something to return.
    public static Task Use(Func<Session, Task> call) => Use(async session =>
    {
        await call(session);
        return true;
    });

    // Started returns the session, starting one if there is none or the last start failed.
    public static Task<Session> Started()
    {
        lock (startingLock)
        {
            if (starting == null || starting.IsFaulted || starting.IsCanceled)
            {
                starting = Start();
            }
            return starting;
        }
    }

    // Request makes a portal request that, refused, says what xenon needs.
    static Task<Dictionary<string, VariantValue>> Request(DBusConnection bus, Func<string, Task<ObjectPath>> ask) =>
        Portal.Request(bus, Access.RemoteDesktop.Missing, ask);

    // Start starts a session on a connection of xenon's own, which it keeps,
    // since the portal ends the session when that connection closes. A start
    // that fails, or that the person refuses or never answers, closes it, so
    // no half-made session stays open.
    static async Task<Session> Start()
    {
        var bus = new DBusConnection(DBusAddress.Session!);
        try
        {
            await bus.ConnectAsync();
            return await StartOn(bus);
        }
        catch
        {
            bus.Dispose();
            throw;
        }
    }

    // StartOn asks for the keyboard and pointer, and for one screen, since
    // absolute pointer positions are given within a shared screen, and
    // pictures come from it.
    static async Task<Session> StartOn(DBusConnection bus)
    {
        var portal = new DBusService(bus, Portal.Name);
        var remoteDesktop = portal.CreateRemoteDesktop(Portal.Path);
        var screenCast = portal.CreateScreenCast(Portal.Path);

        var created = await Request(bus, token => remoteDesktop.CreateSessionAsync(new()
        {
            ["handle_token"] = token,
            ["session_handle_token"] = token,
        }));
        var path = new ObjectPath(created["session_handle"].GetString());

        await Request(bus, token => remoteDesktop.SelectDevicesAsync(path, DeviceOptions(token)));
        await Request(bus, token => screenCast.SelectSourcesAsync(path, new()
        {
            ["handle_token"] = token,
            ["types"] = monitor,
        }));
        var started = await Request(bus, token => remoteDesktop.StartAsync(path, "", new()
        {
            ["handle_token"] = token,
        }));

        if ((started["devices"].GetUInt32() & (keyboard | pointer)) != (keyboard | pointer))
        {
            throw new UnauthorizedAccessException(Access.RemoteDesktop.Missing);
        }
        if (started.TryGetValue("restore_token", out var restoreToken))
        {
            Directory.CreateDirectory(Node.Home);
            await File.WriteAllTextAsync(tokenFile, restoreToken.GetString());
        }
        var stream = started["streams"].GetItem(0);
        return new Session(bus, remoteDesktop, screenCast, path, stream.GetItem(0).GetUInt32(), PlaceOf(stream.GetItem(1)));
    }

    // DeviceOptions asks for the keyboard and pointer until the person takes
    // them back, and passes the last restore token so the portal needn't ask.
    // A version 1 portal, as GNOME 42 has, ignores both and asks at every new
    // session, which is why xenon keeps one session while it runs.
    static Dictionary<string, VariantValue> DeviceOptions(string token)
    {
        var options = new Dictionary<string, VariantValue>
        {
            ["handle_token"] = token,
            ["types"] = keyboard | pointer,
            ["persist_mode"] = rememberUntilRevoked,
        };
        if (File.Exists(tokenFile))
        {
            options["restore_token"] = File.ReadAllText(tokenFile);
        }
        return options;
    }

    // PlaceOf is where a shared screen is on the desktop, from its stream's
    // position and size. A desktop with one screen may leave the position out.
    static Box PlaceOf(VariantValue properties)
    {
        var (x, y) = Pair(properties, "position") ?? (0, 0);
        var (width, height) = Pair(properties, "size") ?? throw new InvalidOperationException("The desktop didn't say how big the shared screen is.");
        return new Box(x, y, width, height);
    }

    // Pair reads a stream property that is two numbers, or null when it is missing.
    static (int, int)? Pair(VariantValue properties, string key)
    {
        for (var i = 0; i < properties.Count; i++)
        {
            var entry = properties.GetDictionaryEntry(i);
            if (entry.Key.GetString() == key)
            {
                return (entry.Value.GetItem(0).GetInt32(), entry.Value.GetItem(1).GetInt32());
            }
        }
        return null;
    }
}
