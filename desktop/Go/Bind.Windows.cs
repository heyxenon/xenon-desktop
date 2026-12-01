using System.Runtime.InteropServices;

namespace Xenon;

// Bind wraps the xenon C library, xenon.dll, from shared/libxenon/cmd/xenon-c.
// Linux runs the same Go code in a process of its own; see Bind.Linux.cs.
sealed unsafe partial class Bind
{
    readonly nuint xenon;
    readonly Action<string, string> onEvent;
    readonly Radio radio = new();

    // Press is raised with each input Go has this computer press, a
    // control.Input as JSON, in order, on a Go thread.
    public event Action<string>? Press;

    // Frame is raised with each frame of a screen this computer watches: the
    // device, and H.264 in Annex B. It comes on a Go thread.
    public event Action<string, byte[]>? Frame;

    // onEvent is called on a Go thread.
    public Bind(string settings, Action<string, string> onEvent)
    {
        this.onEvent = onEvent;
        // Not freed: Go can still send events while stopping.
        var self = GCHandle.Alloc(this);
        nuint x;
        Throw(xenon_new(settings, &OnEvent, &OnPress, &OnFrame, &OnRadio, (nuint)GCHandle.ToIntPtr(self), &x));
        xenon = x;
    }

    // Start joins the network and can take minutes; don't call it on the UI thread.
    public void Start() => Throw(xenon_start(xenon));

    // Stop leaves the network, then stops showing this computer as a
    // keyboard. The Bind can't be used afterwards.
    public void Stop()
    {
        xenon_stop(xenon);
        radio.Close();
    }

    public string Call(string name, string args)
    {
        byte* body;
        Throw(xenon_call(xenon, name, args, &body));
        var json = Marshal.PtrToStringUTF8((nint)body)!;
        xenon_free(body);
        return json;
    }

    // SetPresses tells Go whether this computer can press on itself now.
    public void SetPresses(bool on) => xenon_set_presses(xenon, on);

    // ShareFrame sends Go one frame of this computer's screen, H.264 in Annex
    // B captured at micros.
    public void ShareFrame(byte[] frame, long micros)
    {
        fixed (byte* data = frame)
        {
            xenon_share_frame(xenon, data, frame.Length, micros);
        }
    }

    [UnmanagedCallersOnly]
    static void OnEvent(nuint app, byte* topic, byte* body)
    {
        var bind = (Bind)GCHandle.FromIntPtr((nint)app).Target!;
        bind.onEvent(Marshal.PtrToStringUTF8((nint)topic)!, Marshal.PtrToStringUTF8((nint)body)!);
    }

    [UnmanagedCallersOnly]
    static void OnPress(nuint app, byte* input)
    {
        var bind = (Bind)GCHandle.FromIntPtr((nint)app).Target!;
        bind.Press?.Invoke(Marshal.PtrToStringUTF8((nint)input)!);
    }

    // OnFrame copies the frame, which is valid only during the call.
    [UnmanagedCallersOnly]
    static void OnFrame(nuint app, byte* device, byte* data, int length)
    {
        var bind = (Bind)GCHandle.FromIntPtr((nint)app).Target!;
        bind.Frame?.Invoke(Marshal.PtrToStringUTF8((nint)device)!, new ReadOnlySpan<byte>(data, length).ToArray());
    }

    // OnRadio does a Bluetooth op off Go's thread and tells Go when it's
    // done, or why it failed: Go waits for every op it asks for.
    [UnmanagedCallersOnly]
    static void OnRadio(nuint app, byte* op, nuint done)
    {
        var bind = (Bind)GCHandle.FromIntPtr((nint)app).Target!;
        bind.radio.Run(Marshal.PtrToStringUTF8((nint)op)!).ContinueWith(ran => xenon_radio_done(done, ran.Exception?.InnerException?.Message));
    }

    static void Throw(byte* err)
    {
        if (err == null)
        {
            return;
        }
        var message = Marshal.PtrToStringUTF8((nint)err)!;
        xenon_free(err);
        throw new InvalidOperationException(message);
    }

    [LibraryImport("xenon", StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte* xenon_new(string settings, delegate* unmanaged<nuint, byte*, byte*, void> onEvent, delegate* unmanaged<nuint, byte*, void> onPress, delegate* unmanaged<nuint, byte*, byte*, int, void> onFrame, delegate* unmanaged<nuint, byte*, nuint, void> onRadio, nuint app, nuint* xenon);

    [LibraryImport("xenon")]
    private static partial byte* xenon_start(nuint xenon);

    [LibraryImport("xenon")]
    private static partial void xenon_stop(nuint xenon);

    [LibraryImport("xenon", StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte* xenon_call(nuint xenon, string name, string args, byte** body);

    [LibraryImport("xenon")]
    private static partial void xenon_set_presses(nuint xenon, [MarshalAs(UnmanagedType.Bool)] bool on);

    [LibraryImport("xenon")]
    private static partial void xenon_share_frame(nuint xenon, byte* data, int length, long micros);

    [LibraryImport("xenon", StringMarshalling = StringMarshalling.Utf8)]
    private static partial void xenon_radio_done(nuint done, string? why);

    [LibraryImport("xenon")]
    private static partial void xenon_free(byte* s);
}
