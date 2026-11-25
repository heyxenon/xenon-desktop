using SharpHook.Data;
using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// PortalInput makes input through the desktop's RemoteDesktop portal, which
// is how Wayland lets an app drive the mouse and keyboard. The person allows
// it once in the desktop's dialog. The portal then gives a restore token that
// xenon keeps, so the next session starts without asking again.
sealed class PortalInput : IInputBackend
{
    // The portal's numbers for what xenon asks for.
    const uint keyboard = 1;
    const uint pointer = 2;
    const uint monitor = 1;
    const uint rememberUntilRevoked = 2;
    const uint released = 0;
    const uint pressed = 1;
    const uint verticalAxis = 0;
    const uint horizontalAxis = 1;

    static readonly string tokenFile = Path.Combine(Node.Home, "remote-desktop.token");

    // Session is a started portal session. Absolute pointer positions are
    // given within the screen it shares, Stream, which is Screen on the desktop.
    record Session(DBusConnection Bus, RemoteDesktop RemoteDesktop, ObjectPath Path, uint Stream, Box Screen);

    // There is one session for all of xenon.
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

    // Allowed starts the session, which shows the desktop's dialog the first
    // time, and says whether the person allowed it.
    public async Task<bool> Allowed()
    {
        try
        {
            await Started();
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or DBusExceptionBase or TimeoutException)
        {
            return false;
        }
    }

    public Task Move((int X, int Y) at) => Send(session =>
        session.RemoteDesktop.NotifyPointerMotionAbsoluteAsync(session.Path, [], session.Stream, at.X - session.Screen.X, at.Y - session.Screen.Y));

    public Task Button(MouseButton button, bool down) => Send(session =>
        session.RemoteDesktop.NotifyPointerButtonAsync(session.Path, [], LinuxButton(button), State(down)));

    // The portal turns the wheel down, or right, for positive steps, the other way from Input.
    public Task Wheel(int notches, bool sideways)
    {
        var axis = sideways ? horizontalAxis : verticalAxis;
        return Send(session => session.RemoteDesktop.NotifyPointerAxisDiscreteAsync(session.Path, [], axis, -notches));
    }

    public Task Key(Key key, bool down) => Keysym(key.Keysym, down);

    // Type presses each character's keysym. Latin-1 characters are their own
    // keysym; any other character's is 0x01000000 plus its code point.
    public async Task Type(string text)
    {
        foreach (var character in text.EnumerateRunes())
        {
            var keysym = character.Value;
            if (keysym > 0xff)
            {
                keysym += 0x01000000;
            }
            await Keysym(keysym, down: true);
            await Keysym(keysym, down: false);
        }
    }

    Task Keysym(int keysym, bool down) => Send(session =>
        session.RemoteDesktop.NotifyKeyboardKeysymAsync(session.Path, [], keysym, State(down)));

    static uint State(bool down) => down ? pressed : released;

    // LinuxButton is the button's Linux input code: BTN_LEFT or BTN_RIGHT.
    static int LinuxButton(MouseButton button)
    {
        const int left = 0x110;
        const int right = 0x111;
        if (button == MouseButton.Button2)
        {
            return right;
        }
        return left;
    }

    // Send makes one input call. Every call also takes options, of which xenon
    // passes none ([]). When the session has ended, as when the person stops
    // it from the desktop, it is forgotten and its connection closed, so the
    // next call starts a new one.
    async Task Send(Func<Session, Task> call)
    {
        var session = await Started();
        try
        {
            await call(session);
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

    // Started returns the session, starting one if there is none or the last start failed.
    static Task<Session> Started()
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

    // Request makes a portal request that, refused, says xenon needs control.
    static Task<Dictionary<string, VariantValue>> Request(DBusConnection bus, Func<string, Task<ObjectPath>> ask) =>
        Portal.Request(bus, Access.Control.Missing, ask);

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
    // absolute pointer positions are given within a shared screen.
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
            throw new UnauthorizedAccessException(Access.Control.Missing);
        }
        if (started.TryGetValue("restore_token", out var restoreToken))
        {
            Directory.CreateDirectory(Node.Home);
            await File.WriteAllTextAsync(tokenFile, restoreToken.GetString());
        }
        var stream = started["streams"].GetItem(0);
        return new Session(bus, remoteDesktop, path, stream.GetItem(0).GetUInt32(), PlaceOf(stream.GetItem(1)));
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
