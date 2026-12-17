using System.Text.Json;
using System.Threading.Channels;
using SharpHook.Data;

namespace Xenon;

// Pressed is one press from a device that controls this one, Go's
// control.Input: exactly one field is set.
sealed record Pressed(string? Text, PressedKey? Key, PressedMouse? Mouse, PressedTouch? Touch, bool Release);

sealed record PressedKey(string Name, bool Down);

// X and Y are 0..1 across and down the screen; Wheel is pixels, up when more than 0.
sealed record PressedMouse(double X, double Y, int Buttons, int Wheel);

sealed record PressedTouch(int Finger, double X, double Y, bool Down);

// Presser presses on this computer, in order, for the device that controls
// it. Presses come on Go's thread and wait in a queue, so none overtakes
// another.
sealed class Presser
{
    // A wheel notch is about 40 pixels, as Go's Bluetooth mouse counts it.
    const int notch = 40;

    static readonly (int Bit, MouseButton Button)[] buttons = [(1, MouseButton.Button1), (2, MouseButton.Button2), (4, MouseButton.Button3)];

    readonly Channel<string> waiting = Channel.CreateUnbounded<string>(new() { SingleReader = true });
    readonly HashSet<string> keysDown = [];
    int buttonsDown;
    (double X, double Y) last = (0.5, 0.5); // where the pointer was put last
    int wheelLeft;

    // Off the UI thread: typing on X11 remaps a key and waits, and xenon's
    // own window, when it has the focus, must read the key meanwhile.
    public Presser() => _ = Task.Run(Run);

    public void Press(string input) => waiting.Writer.TryWrite(input);

    async Task Run()
    {
        await foreach (var input in waiting.Reader.ReadAllAsync())
        {
            try
            {
                await Press(JsonSerializer.Deserialize<Pressed>(input, GoJson.Options)!);
            }
            catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
            {
                // A key this computer has no name for, or input it can't make now: the rest still press.
            }
        }
    }

    async Task Press(Pressed pressed)
    {
        if (pressed.Text is { } text)
        {
            await Input.Type(text);
        }
        else if (pressed.Key is { } key)
        {
            await Input.Hold(key.Name, key.Down);
            _ = key.Down ? keysDown.Add(key.Name) : keysDown.Remove(key.Name);
        }
        else if (pressed.Mouse is { } mouse)
        {
            await Point(mouse.X, mouse.Y, mouse.Buttons);
            await Roll(mouse.Wheel);
        }
        else if (pressed.Touch is { Finger: 0 } touch)
        {
            // A mouse has one pointer, so only the first finger presses.
            await Point(touch.X, touch.Y, touch.Down ? 1 : 0);
        }
        else if (pressed.Release)
        {
            await LetGo();
        }
    }

    async Task Point(double x, double y, int held)
    {
        last = (x, y);
        var area = await Screens.Area();
        await Input.PointTo(((int)(area.X + x * area.Width), (int)(area.Y + y * area.Height)));
        foreach (var (bit, button) in buttons)
        {
            if ((held & bit) != (buttonsDown & bit))
            {
                await Input.Hold(button, (held & bit) != 0);
            }
        }
        buttonsDown = held;
    }

    // The rest of a notch waits for the next scroll.
    async Task Roll(int pixels)
    {
        wheelLeft += pixels;
        var notches = wheelLeft / notch;
        if (notches != 0)
        {
            wheelLeft -= notches * notch;
            await Input.Roll(notches);
        }
    }

    // LetGo lifts every key and button still down, as control ends.
    async Task LetGo()
    {
        foreach (var key in keysDown)
        {
            await Input.Hold(key, false);
        }
        keysDown.Clear();
        await Point(last.X, last.Y, 0);
    }
}
