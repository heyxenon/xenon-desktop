using SharpHook.Data;
using SharpHook.Simulation;

namespace Xenon;

// Input drives the mouse and keyboard through SharpHook, the same on both
// OSes. On Linux it uses X11's XTest; on Wayland it needs write access to
// /dev/uinput and has no absolute pointer positions.
static class Input
{
    static readonly EventSimulator simulator = EventSimulator.Create("xenon");

    public static void Click((int X, int Y) at)
    {
        var result = simulator.Sequence()
            .AddMouseMovement((short)at.X, (short)at.Y)
            .AddMousePress(MouseButton.Button1)
            .AddMouseRelease(MouseButton.Button1)
            .Simulate();
        Check(result);
    }

    static void Check(UioHookResult result)
    {
        if (result != UioHookResult.Success)
        {
            throw new InvalidOperationException($"The input didn't reach the app ({result}).");
        }
    }
}
