using SharpHook.Data;
using SharpHook.Simulation;

namespace Xenon;

// SharpHookInput makes input through SharpHook: SendInput on Windows, and
// X11's XTest on Linux.
sealed class SharpHookInput : IInputBackend
{
    // One wheel notch is a rotation of 120.
    const int notch = 120;

    readonly EventSimulator simulator = EventSimulator.Create("xenon");

    // Allowed is true: nothing asks the person.
    public Task<bool> Allowed() => Task.FromResult(true);

    public bool AllowedNow => true;

    public Task Move((int X, int Y) at) => Check(simulator.SimulateMouseMovement((short)at.X, (short)at.Y));

    public Task Button(MouseButton button, bool down)
    {
        if (down)
        {
            return Check(simulator.SimulateMousePress(button));
        }
        return Check(simulator.SimulateMouseRelease(button));
    }

    // SharpHook turns the wheel up, or left, for a positive rotation.
    public Task Wheel(int notches, bool sideways)
    {
        var axis = sideways ? MouseWheelScrollDirection.Horizontal : MouseWheelScrollDirection.Vertical;
        return Check(simulator.SimulateMouseWheel((short)(notches * notch), axis));
    }

    public Task Key(Input.Key key, bool down)
    {
        if (down)
        {
            return Check(simulator.SimulateKeyPress(key.Code));
        }
        return Check(simulator.SimulateKeyRelease(key.Code));
    }

    public Task Type(string text) => Check(simulator.SimulateTextEntry(text));

    static Task Check(UioHookResult result)
    {
        if (result != UioHookResult.Success)
        {
            throw new InvalidOperationException($"The input didn't reach the app ({result}).");
        }
        return Task.CompletedTask;
    }
}
