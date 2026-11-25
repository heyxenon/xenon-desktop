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
    // given within the screen it shares, Stream, whose top-left corner is at
    // Left, Top on the desktop.
    record Session(RemoteDesktop RemoteDesktop, ObjectPath Path, uint Stream, int Left, int Top);

    // There is one session for all of xenon.
    static Task<Session>? starting;
    static readonly Lock startingLock = new();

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
        session.RemoteDesktop.NotifyPointerMotionAbsoluteAsync(session.Path, [], session.Stream, at.X - session.Left, at.Y - session.Top));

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
    // it from the desktop, it is forgotten, so the next call starts a new one.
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

    // Start asks for the keyboard and pointer, and for one screen, since
    // absolute pointer positions are given within a shared screen.
    static async Task<Session> Start()
    {
        // The portal ends the session when this connection closes, so xenon
        // opens one of its own and keeps it.
        var bus = new DBusConnection(DBusAddress.Session!);
        await bus.ConnectAsync();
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
        var (left, top) = Position(stream.GetItem(1));
        return new Session(remoteDesktop, path, stream.GetItem(0).GetUInt32(), left, top);
    }

    // DeviceOptions asks for the keyboard and pointer until the person takes
    // them back, and passes the last restore token so the portal needn't ask.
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

    // Position is where a shared screen's top-left corner is on the desktop.
    // A desktop with one screen may leave it out.
    static (int Left, int Top) Position(VariantValue properties)
    {
        for (var i = 0; i < properties.Count; i++)
        {
            var entry = properties.GetDictionaryEntry(i);
            if (entry.Key.GetString() == "position")
            {
                var position = entry.Value;
                return (position.GetItem(0).GetInt32(), position.GetItem(1).GetInt32());
            }
        }
        return (0, 0);
    }
}
