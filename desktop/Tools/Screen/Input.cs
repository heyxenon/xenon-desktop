using System.Diagnostics;
using System.Globalization;
using SharpHook.Data;

namespace Xenon;

// Input drives the mouse and keyboard. On Windows and X11 it goes through
// SharpHook; on Wayland, where apps can't make input themselves, through the
// desktop's RemoteDesktop portal.
static partial class Input
{
    // The backend is made on first use, and made again after a failed try, so
    // a backend that can't start fails one call rather than every call until
    // xenon restarts.
    static readonly Lazy<IInputBackend> lazyBackend = new(MakeBackend, LazyThreadSafetyMode.PublicationOnly);

    static IInputBackend Backend => lazyBackend.Value;

    // A drag takes DragDuration unless the person says.
    public static readonly TimeSpan DragDuration = TimeSpan.FromSeconds(0.3);

    // Drags and glides move the pointer this many times a second.
    const int stepsPerSecond = 60;

    // Wayland doesn't tell apps where the pointer is, so xenon remembers where it last put it.
    static (int X, int Y)? pointer;

    // A scroll turns the wheel five notches and a zoom three: enough to see a
    // change, and little enough not to skip past what was wanted.
    const int scrollNotches = 5;
    const int zoomNotches = 3;

    // The keys with names. Their keysyms come from X11's keysymdef.h.
    static readonly Dictionary<string, Key> named = new()
    {
        ["enter"] = new(KeyCode.VcEnter, 0xff0d),
        ["return"] = new(KeyCode.VcEnter, 0xff0d),
        ["esc"] = new(KeyCode.VcEscape, 0xff1b),
        ["escape"] = new(KeyCode.VcEscape, 0xff1b),
        ["tab"] = new(KeyCode.VcTab, 0xff09),
        ["space"] = new(KeyCode.VcSpace, 0x20),
        ["backspace"] = new(KeyCode.VcBackspace, 0xff08),
        ["delete"] = new(KeyCode.VcDelete, 0xffff),
        ["up"] = new(KeyCode.VcUp, 0xff52),
        ["down"] = new(KeyCode.VcDown, 0xff54),
        ["left"] = new(KeyCode.VcLeft, 0xff51),
        ["right"] = new(KeyCode.VcRight, 0xff53),
        ["home"] = new(KeyCode.VcHome, 0xff50),
        ["end"] = new(KeyCode.VcEnd, 0xff57),
        ["pageup"] = new(KeyCode.VcPageUp, 0xff55),
        ["pagedown"] = new(KeyCode.VcPageDown, 0xff56),
        ["menu"] = new(KeyCode.VcContextMenu, 0xff67),
    };

    // Windows and Super aren't here: their shortcuts leave the app.
    static readonly Dictionary<string, Key> modifiers = new()
    {
        ["ctrl"] = new(KeyCode.VcLeftControl, 0xffe3),
        ["alt"] = new(KeyCode.VcLeftAlt, 0xffe9),
        ["shift"] = new(KeyCode.VcLeftShift, 0xffe1),
    };

    static readonly Key control = modifiers["ctrl"];

    private static partial IInputBackend MakeBackend();

    // Allowed says whether xenon may drive the mouse and keyboard. Only the
    // portal asks the person, the first time.
    public static Task<bool> Allowed() => Backend.Allowed();

    // Unlike Allowed, never asks the person.
    public static bool AllowedNow => Backend.AllowedNow;

    public static async Task Click((int X, int Y) at)
    {
        await Move(at);
        await Backend.Button(MouseButton.Button1, down: true);
        await Backend.Button(MouseButton.Button1, down: false);
    }

    // Click presses a button at a point and holds it for hold, which is a long
    // press. A stopped call still lets go of the button.
    public static async Task Click((int X, int Y) at, TimeSpan hold, bool right, CancellationToken stop)
    {
        var button = MouseButton.Button1;
        if (right)
        {
            button = MouseButton.Button2;
        }
        await Move(at);
        await Backend.Button(button, down: true);
        try
        {
            await Task.Delay(hold, stop);
        }
        finally
        {
            await Backend.Button(button, down: false);
        }
    }

    // Drag holds the left button down from one point to another, moving in
    // even steps. A stopped call lets go of the button where the drag is.
    public static async Task Drag((int X, int Y) from, (int X, int Y) to, TimeSpan duration, CancellationToken stop)
    {
        var steps = Math.Max(1, (int)(duration.TotalSeconds * stepsPerSecond));
        await Move(from);
        await Backend.Button(MouseButton.Button1, down: true);
        try
        {
            for (var step = 1; step <= steps; step++)
            {
                await Task.Delay(duration / steps, stop);
                var x = from.X + (to.X - from.X) * step / steps;
                var y = from.Y + (to.Y - from.Y) * step / steps;
                await Move((x, y));
            }
        }
        finally
        {
            await Backend.Button(MouseButton.Button1, down: false);
        }
    }

    // Glide moves the pointer from where xenon last put it to a point, eased, so the person can follow it.
    public static async Task Glide((int X, int Y) to)
    {
        if (pointer is not { } from)
        {
            return;
        }
        var length = CursorLook.GlideTime(double.Hypot(to.X - from.X, to.Y - from.Y));
        var steps = Math.Max(1, (int)(length.TotalSeconds * stepsPerSecond));
        for (var step = 1; step <= steps; step++)
        {
            var eased = CursorLook.Ease.Ease((double)step / steps);
            await Move((from.X + (int)((to.X - from.X) * eased), from.Y + (int)((to.Y - from.Y) * eased)));
            await Task.Delay(length / steps);
        }
    }

    static async Task Move((int X, int Y) at)
    {
        await Backend.Move(at);
        pointer = at;
    }

    // Scroll turns the wheel at a point: up shows what is above, as the wheel does.
    public static async Task Scroll((int X, int Y) at, string direction)
    {
        var (notches, sideways) = direction switch
        {
            "up" => (scrollNotches, false),
            "down" => (-scrollNotches, false),
            "left" => (scrollNotches, true),
            "right" => (-scrollNotches, true),
            _ => throw new UnreachableException(),
        };
        await Move(at);
        await Backend.Wheel(notches, sideways);
    }

    // Zoom turns the wheel with ctrl held, which is what a computer has instead of a pinch.
    public static async Task Zoom((int X, int Y) at, string direction)
    {
        var notches = direction switch
        {
            "in" => zoomNotches,
            "out" => -zoomNotches,
            _ => throw new UnreachableException(),
        };
        await Move(at);
        await Backend.Key(control, down: true);
        try
        {
            await Backend.Wheel(notches, sideways: false);
        }
        finally
        {
            await Backend.Key(control, down: false);
        }
    }

    // PressKeys presses a key or a chord, such as enter, f5 or ctrl+s. The last
    // name is the key; the names before it are modifiers held down with it.
    public static async Task PressKeys(string chord)
    {
        var names = chord.ToLowerInvariant().Split('+');
        var keys = new List<Key>();
        foreach (var name in names[..^1])
        {
            keys.Add(Modifier(name));
        }
        keys.Add(KeyNamed(names[^1]));
        await Chord(keys);
    }

    // Chord presses the keys in order and lets them go in reverse.
    static async Task Chord(List<Key> keys)
    {
        foreach (var key in keys)
        {
            await Backend.Key(key, down: true);
        }
        foreach (var key in Enumerable.Reverse(keys))
        {
            await Backend.Key(key, down: false);
        }
    }

    // KeyNamed takes a named key, a letter or digit, or F1 to F12.
    static Key KeyNamed(string name)
    {
        if (named.TryGetValue(name, out var key))
        {
            return key;
        }
        if (IsLetterOrDigit(name))
        {
            // A letter's or digit's keysym is its character code.
            return new(SharpHookCode(name), name[0]);
        }
        if (IsFunctionKey(name))
        {
            // F1's keysym is 0xffbe, and F2 to F12 follow it.
            var number = int.Parse(name[1..], CultureInfo.InvariantCulture);
            return new(SharpHookCode(name), 0xffbe + number - 1);
        }
        throw new ArgumentException($"There is no key called {name}.");
    }

    // SharpHook names the other keys after what they show: VcA, Vc1, VcF5.
    static KeyCode SharpHookCode(string name) => Enum.Parse<KeyCode>("Vc" + name.ToUpperInvariant());

    static bool IsLetterOrDigit(string name) => name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]);

    static bool IsFunctionKey(string name)
    {
        if (!name.StartsWith('f') || !int.TryParse(name[1..], out var number))
        {
            return false;
        }
        return number >= 1 && number <= 12;
    }

    static Key Modifier(string name)
    {
        if (modifiers.TryGetValue(name, out var modifier))
        {
            return modifier;
        }
        throw new ArgumentException($"There is no modifier called {name}.");
    }

    // Type enters text as characters, whatever the keyboard layout.
    public static Task Type(string text) => Backend.Type(text);

    // Presses from a device that controls this one come one at a time: the
    // pointer, a button, the wheel, or a key by control.Input's names.
    public static Task PointTo((int X, int Y) at) => Backend.Move(at);

    public static Task Hold(MouseButton button, bool down) => Backend.Button(button, down);

    public static Task Roll(int notches) => Backend.Wheel(notches, sideways: false);

    public static Task Hold(string key, bool down) => Backend.Key(modifiers.GetValueOrDefault(key) ?? KeyNamed(key), down);

    public static Task SelectAll() => Chord([control, KeyNamed("a")]);

    // Key is a key as SharpHook names it and as its X keysym, which the portal takes.
    public sealed record Key(KeyCode Code, int Keysym);
}

// IInputBackend is one way to make input: SharpHook or the portal.
interface IInputBackend
{
    // Allowed says whether the person lets xenon make input this way.
    Task<bool> Allowed();

    // Never asks the person.
    bool AllowedNow { get; }

    // Move puts the pointer at a point on the screen, in screen pixels.
    Task Move((int X, int Y) at);

    Task Button(MouseButton button, bool down);

    // Wheel turns the wheel; positive notches turn it up, or left when sideways.
    Task Wheel(int notches, bool sideways);

    Task Key(Input.Key key, bool down);

    Task Type(string text);
}
