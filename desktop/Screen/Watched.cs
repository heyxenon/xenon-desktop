using System.Text.Json;
using System.Threading.Channels;
using Avalonia.Threading;

namespace Xenon;

// Watched is one screen this computer watches: its pictures as they decode,
// and control of it, with each press sent in order.
sealed class Watched
{
    static readonly JsonSerializerOptions web = new(JsonSerializerDefaults.Web);

    readonly Bind xenon;
    readonly IDecoder? decoder;
    readonly Channel<object> presses = Channel.CreateUnbounded<object>(new() { SingleReader = true });

    public string Device { get; }

    // Control says the watch began with control, as a tool asked.
    public bool Control { get; }

    // Problem says why the pictures can't be shown here, e.g. a missing decoder.
    public string? Problem { get; }

    // Pictured comes with each decoded picture, on a thread of its own.
    public event Action<Decoded>? Pictured;

    // Ended says the watch ended, with Go's reason or null; on the UI thread.
    public event Action<string?>? Ended;

    // Released says control ended, from either side; on the UI thread.
    public event Action? Released;

    public event Action? Closed;

    public Watched(Bind xenon, string device, bool control)
    {
        this.xenon = xenon;
        Device = device;
        Control = control;
        try
        {
            decoder = Video.Decode(picture => Pictured?.Invoke(picture));
        }
        catch (Exception failure) when (failure is InvalidOperationException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException)
        {
            Problem = failure.Message;
        }
        _ = SendPresses();
    }

    // Push takes a frame on Go's thread.
    public void Push(byte[] frame) => decoder?.Push(frame);

    public void End(string? why) => Dispatcher.UIThread.Post(() => Ended?.Invoke(why));

    public void OnReleased() => Dispatcher.UIThread.Post(() => Released?.Invoke());

    // TakeControl asks Go to control the device, whose person may say no;
    // it answers null, or why not.
    public Task<string?> TakeControl() => Call("control", new { target = Device });

    public Task<string?> Release() => Call("release", new { target = Device });

    // Press sends one control.Input, e.g. new { mouse = new { x, y, buttons, wheel } }.
    public void Press(object input) => presses.Writer.TryWrite(input);

    // Close lets go of the device, stops watching and frees the decoder;
    // closing again does nothing.
    public async Task Close()
    {
        if (!presses.Writer.TryComplete())
        {
            return;
        }
        decoder?.Dispose();
        Closed?.Invoke();
        await Release();
        await Call("unwatch", new { device = Device });
    }

    async Task SendPresses()
    {
        await foreach (var input in presses.Reader.ReadAllAsync())
        {
            var press = JsonSerializer.SerializeToElement(input, web);
            var withTarget = new Dictionary<string, object> { ["target"] = Device };
            foreach (var field in press.EnumerateObject())
            {
                withTarget[field.Name] = field.Value;
            }
            await Call("press", withTarget);
        }
    }

    async Task<string?> Call(string name, object args)
    {
        try
        {
            await Task.Run(() => xenon.Call(name, JsonSerializer.Serialize(args, web)));
            return null;
        }
        catch (InvalidOperationException failure)
        {
            return failure.Message;
        }
    }
}
