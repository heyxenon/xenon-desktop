using SharpHook.Data;
using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// PortalInput makes input through xenon's RemoteDesktop portal session,
// which is how Wayland lets an app drive the mouse and keyboard. Every call
// also takes options, of which xenon passes none ([]).
sealed class PortalInput : IInputBackend
{
    // The portal's numbers for key and button states, and wheel axes.
    const uint released = 0;
    const uint pressed = 1;
    const uint verticalAxis = 0;
    const uint horizontalAxis = 1;

    // Allowed starts the session, which shows the desktop's dialog the first
    // time, and says whether the person allowed it.
    public async Task<bool> Allowed()
    {
        try
        {
            await RemoteSession.Started();
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or DBusExceptionBase or TimeoutException)
        {
            return false;
        }
    }

    // True once a session runs, or a kept token will start one without asking.
    public bool AllowedNow => RemoteSession.Allowed;

    // Move places the pointer in the shared screen's own pixels, as
    // ScreenStream.Area measures them.
    public Task Move((int X, int Y) at) => RemoteSession.Use(session =>
        session.RemoteDesktop.NotifyPointerMotionAbsoluteAsync(session.Path, [], session.Stream, at.X, at.Y));

    public Task Button(MouseButton button, bool down) => RemoteSession.Use(session =>
        session.RemoteDesktop.NotifyPointerButtonAsync(session.Path, [], LinuxButton(button), State(down)));

    // The portal turns the wheel down, or right, for positive steps, the other way from Input.
    public Task Wheel(int notches, bool sideways)
    {
        var axis = sideways ? horizontalAxis : verticalAxis;
        return RemoteSession.Use(session => session.RemoteDesktop.NotifyPointerAxisDiscreteAsync(session.Path, [], axis, -notches));
    }

    public Task Key(Input.Key key, bool down) => Keysym(key.Keysym, down);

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

    static Task Keysym(int keysym, bool down) => RemoteSession.Use(session =>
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
}
