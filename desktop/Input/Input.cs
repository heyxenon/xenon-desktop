using System.Diagnostics;
using SharpHook.Data;
using SharpHook.Simulation;

namespace Xenon;

// Input drives the mouse and keyboard through SharpHook, the same on both
// OSes. On Linux it uses X11's XTest; on Wayland it needs write access to
// /dev/uinput and has no absolute pointer positions.
static class Input
{
    static readonly EventSimulator simulator = EventSimulator.Create("xenon");

    // A drag takes dragDuration unless the person says, moving dragStepsPerSecond times a second.
    static readonly TimeSpan dragDuration = TimeSpan.FromSeconds(0.3);
    const int dragStepsPerSecond = 60;

    // A scroll turns the wheel five notches and a zoom three, as old xenon did. One notch is 120.
    const short scrollTurn = 5 * 120;
    const short zoomTurn = 3 * 120;

    public static void Click((int X, int Y) at)
    {
        var result = simulator.Sequence()
            .AddMouseMovement((short)at.X, (short)at.Y)
            .AddMousePress(MouseButton.Button1)
            .AddMouseRelease(MouseButton.Button1)
            .Simulate();
        Check(result);
    }

    // Press presses a button at a point and holds it for hold, which is a long press.
    public static async Task Press((int X, int Y) at, TimeSpan hold, bool right)
    {
        var button = MouseButton.Button1;
        if (right)
        {
            button = MouseButton.Button2;
        }
        var down = simulator.Sequence()
            .AddMouseMovement((short)at.X, (short)at.Y)
            .AddMousePress(button)
            .Simulate();
        Check(down);
        await Task.Delay(hold);
        Check(simulator.SimulateMouseRelease(button));
    }

    // Drag holds the left button down from one point to another, moving in even steps.
    public static async Task Drag((int X, int Y) from, (int X, int Y) to, TimeSpan? duration)
    {
        var taking = duration ?? dragDuration;
        var steps = Math.Max(1, (int)(taking.TotalSeconds * dragStepsPerSecond));
        var down = simulator.Sequence()
            .AddMouseMovement((short)from.X, (short)from.Y)
            .AddMousePress(MouseButton.Button1)
            .Simulate();
        Check(down);
        for (var step = 1; step <= steps; step++)
        {
            await Task.Delay(taking / steps);
            var x = from.X + (to.X - from.X) * step / steps;
            var y = from.Y + (to.Y - from.Y) * step / steps;
            Check(simulator.SimulateMouseMovement((short)x, (short)y));
        }
        Check(simulator.SimulateMouseRelease(MouseButton.Button1));
    }

    // Scroll turns the wheel at a point: up shows what is above, as the wheel does.
    public static void Scroll((int X, int Y) at, string direction)
    {
        // SharpHook turns the wheel up or left for a positive rotation.
        var (rotation, axis) = direction switch
        {
            "up" => (scrollTurn, MouseWheelScrollDirection.Vertical),
            "down" => (-scrollTurn, MouseWheelScrollDirection.Vertical),
            "left" => (scrollTurn, MouseWheelScrollDirection.Horizontal),
            "right" => (-scrollTurn, MouseWheelScrollDirection.Horizontal),
            _ => throw new UnreachableException(),
        };
        var result = simulator.Sequence()
            .AddMouseMovement((short)at.X, (short)at.Y)
            .AddMouseWheel((short)rotation, axis)
            .Simulate();
        Check(result);
    }

    // Zoom turns the wheel with ctrl held, which is what a computer has instead of a pinch.
    public static void Zoom((int X, int Y) at, string direction)
    {
        var rotation = direction switch
        {
            "in" => zoomTurn,
            "out" => -zoomTurn,
            _ => throw new UnreachableException(),
        };
        var result = simulator.Sequence()
            .AddMouseMovement((short)at.X, (short)at.Y)
            .AddKeyPress(KeyCode.VcLeftControl)
            .AddMouseWheel((short)rotation)
            .AddKeyRelease(KeyCode.VcLeftControl)
            .Simulate();
        Check(result);
    }

    // Type enters text as characters, whatever the keyboard layout.
    public static void Type(string text)
    {
        Check(simulator.SimulateTextEntry(text));
    }

    public static void SelectAll()
    {
        Check(simulator.SimulateKeyStroke(KeyCode.VcLeftControl, KeyCode.VcA));
    }

    static void Check(UioHookResult result)
    {
        if (result != UioHookResult.Success)
        {
            throw new InvalidOperationException($"The input didn't reach the app ({result}).");
        }
    }
}
