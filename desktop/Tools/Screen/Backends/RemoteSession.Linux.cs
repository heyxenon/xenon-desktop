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
    // node Stream.
    public sealed record Session(DBusConnection Bus, RemoteDesktop RemoteDesktop, ScreenCast ScreenCast, ObjectPath Path, uint Stream);

    static Task<Session>? starting;
    static CancellationTokenSource stopStarting = new();
    static int waiting; // callers waiting for starting
    static readonly Lock startingLock = new();

    // Use makes one call on the session. A call that fails because the session
    // has ended, as when the person stops it from the desktop, closes it, so
    // the next call starts a new one. Cancel stops waiting for the session.
    public static async Task<T> Use<T>(Func<Session, Task<T>> call, CancellationToken cancel = default)
    {
        var session = await Started(cancel);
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

    // Allowed says the person allowed a session: one runs, or a kept token
    // starts the next without asking.
    public static bool Allowed => starting is { IsCompletedSuccessfully: true } || File.Exists(tokenFile);

    // Started returns the session, starting one if there is none or the last
    // start failed. Once every caller waiting for a start has cancelled, the
    // start stops, and the desktop's dialog with it.
    public static async Task<Session> Started(CancellationToken cancel = default)
    {
        Task<Session> start;
        lock (startingLock)
        {
            if (starting == null || starting.IsFaulted || starting.IsCanceled)
            {
                stopStarting = new CancellationTokenSource();
                starting = Start(stopStarting.Token);
            }
            start = starting;
            waiting++;
        }
        try
        {
            return await start.WaitAsync(cancel);
        }
        finally
        {
            lock (startingLock)
            {
                if (--waiting == 0 && !start.IsCompleted)
                {
                    stopStarting.Cancel();
                }
            }
        }
    }

    // Request makes a portal request that, refused, says what xenon needs.
    static Task<Dictionary<string, VariantValue>> Request(DBusConnection bus, Func<string, Task<ObjectPath>> ask, CancellationToken cancel) =>
        Portal.Request(bus, Words.Access.AllowScreenAndInput, ask, cancel);

    // Start starts a session on a connection of xenon's own, which it keeps,
    // since the portal ends the session when that connection closes. A start
    // that fails, or that the person refuses or never answers, closes it, so
    // no half-made session stays open.
    static async Task<Session> Start(CancellationToken cancel)
    {
        var bus = new DBusConnection(DBusAddress.Session!);
        try
        {
            await bus.ConnectAsync();
            return await StartOn(bus, cancel);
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
    static async Task<Session> StartOn(DBusConnection bus, CancellationToken cancel)
    {
        var portal = new DBusService(bus, Portal.Name);
        var remoteDesktop = portal.CreateRemoteDesktop(Portal.Path);
        var screenCast = portal.CreateScreenCast(Portal.Path);

        var created = await Request(bus, token => remoteDesktop.CreateSessionAsync(new()
        {
            ["handle_token"] = token,
            ["session_handle_token"] = token,
        }), cancel);
        var path = new ObjectPath(created["session_handle"].GetString());

        await Request(bus, token => remoteDesktop.SelectDevicesAsync(path, DeviceOptions(token)), cancel);
        await Request(bus, token => screenCast.SelectSourcesAsync(path, new()
        {
            ["handle_token"] = token,
            ["types"] = monitor,
        }), cancel);
        var started = await Request(bus, token => remoteDesktop.StartAsync(path, "", new()
        {
            ["handle_token"] = token,
        }), cancel);

        // GNOME's dialog shares the screen with Allow Remote Interaction off
        // unless the person turns it on, and no option asks for it on.
        var devices = started.TryGetValue("devices", out var given) ? given.GetUInt32() : 0;
        if ((devices & (keyboard | pointer)) != (keyboard | pointer))
        {
            throw new UnauthorizedAccessException(Words.Access.AllowInteraction);
        }
        if (started.TryGetValue("restore_token", out var restoreToken))
        {
            Directory.CreateDirectory(Node.Home);
            await File.WriteAllTextAsync(tokenFile, restoreToken.GetString(), CancellationToken.None);
        }
        var stream = started["streams"].GetItem(0);
        return new Session(bus, remoteDesktop, screenCast, path, stream.GetItem(0).GetUInt32());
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
}
