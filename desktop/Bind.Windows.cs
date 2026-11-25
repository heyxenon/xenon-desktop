using System.Runtime.InteropServices;

namespace Xenon;

// Bind wraps the xenon C library, xenon.dll, from shared/libxenon/cmd/xenon-c.
// Linux runs the same Go code in a process of its own; see Bind.Linux.cs.
sealed unsafe partial class Bind
{
    readonly nuint xenon;
    readonly Action<string, string> onEvent;

    // onEvent is called on a Go thread.
    public Bind(string settings, Action<string, string> onEvent)
    {
        this.onEvent = onEvent;
        // Not freed: Go can still send events while stopping.
        var self = GCHandle.Alloc(this);
        nuint x;
        Throw(xenon_new(settings, &OnEvent, (nuint)GCHandle.ToIntPtr(self), &x));
        xenon = x;
    }

    // Start joins the network and can take minutes; don't call it on the UI thread.
    public void Start() => Throw(xenon_start(xenon));

    // Stop leaves the network. The Bind can't be used afterwards.
    public void Stop() => xenon_stop(xenon);

    public string Call(string name, string args)
    {
        byte* body;
        Throw(xenon_call(xenon, name, args, &body));
        var json = Marshal.PtrToStringUTF8((nint)body)!;
        xenon_free(body);
        return json;
    }

    [UnmanagedCallersOnly]
    static void OnEvent(nuint app, byte* topic, byte* body)
    {
        var bind = (Bind)GCHandle.FromIntPtr((nint)app).Target!;
        bind.onEvent(Marshal.PtrToStringUTF8((nint)topic)!, Marshal.PtrToStringUTF8((nint)body)!);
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
    private static partial byte* xenon_new(string settings, delegate* unmanaged<nuint, byte*, byte*, void> onEvent, nuint app, nuint* xenon);

    [LibraryImport("xenon")]
    private static partial byte* xenon_start(nuint xenon);

    [LibraryImport("xenon")]
    private static partial void xenon_stop(nuint xenon);

    [LibraryImport("xenon", StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte* xenon_call(nuint xenon, string name, string args, byte** body);

    [LibraryImport("xenon")]
    private static partial void xenon_free(byte* s);
}
