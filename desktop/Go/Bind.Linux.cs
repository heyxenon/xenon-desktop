using System.Diagnostics;
using System.Text.Json;

namespace Xenon;

// Bind runs xenon's Go side, core/libxenon/cmd/xenon-stdio, as a process of
// its own and talks to it in JSON lines over its stdin and stdout. Linux can't
// load the Go code as a library the way Windows does; that command's doc says why.
sealed class Bind
{
    // Message is one line from Go: a reply, with its request's id; an event,
    // with its topic; an input to press; a frame of a watched screen, with its
    // device; or a Bluetooth op for Radio, with the id its answer carries.
    sealed record Message(long Id, string? Topic, string? Body, string? Error, string? Press, string? Frame, byte[]? Data, string? Radio);

    const string stopped = "xenon's background process stopped";

    // Go can't unlink once it stops, so Stop lets go of Bluetooth itself, for this long at most.
    static readonly TimeSpan letGoLimit = TimeSpan.FromSeconds(2);

    readonly Process process;
    readonly Action<string, string> onEvent;
    readonly Radio radio = new();
    // The requests waiting for a reply, by id. Its lock also guards ended and running.
    readonly Dictionary<long, TaskCompletionSource<Message>> waiting = [];
    bool ended; // Go's process has ended
    bool running; // from Go accepting the settings until Stop
    long lastId;

    // Press is raised with each input Go has this computer press, a
    // control.Input as JSON, in order, on a background thread.
    public event Action<string>? Press;

    // Frame is raised with each frame of a screen this computer watches: the
    // device, and H.264 in Annex B. It comes on a background thread.
    public event Action<string, byte[]>? Frame;

    // onEvent is called on a background thread.
    public Bind(string settings, Action<string, string> onEvent)
    {
        this.onEvent = onEvent;
        process = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "xenon-stdio"))
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        })!;
        new Thread(Read) { IsBackground = true, Name = "xenon-stdio" }.Start();
        Send(0, settings); // Go replies to the settings with id 0
        lock (waiting)
        {
            running = true;
        }
    }

    // Start joins the network and can take minutes; don't call it on the UI thread.
    public void Start() => Request("start");

    // Stop leaves the network: Go stops once its stdin closes. The Bind can't be used afterwards.
    public void Stop()
    {
        lock (waiting)
        {
            running = false;
        }
        lock (process.StandardInput)
        {
            process.StandardInput.Close();
        }
        process.WaitForExit();
        radio.Close().Wait(letGoLimit);
    }

    public string Call(string name, string args) => Request("call", name, args);

    // SetPresses tells Go whether this computer can press on itself now.
    public void SetPresses(bool on)
    {
        var id = Interlocked.Increment(ref lastId);
        Send(id, JsonSerializer.Serialize(new { id, func = "setPresses", on }));
    }

    // ShareFrame sends Go one frame of this computer's screen, H.264 in Annex
    // B captured at micros, and doesn't wait: frames get no reply.
    public void ShareFrame(byte[] frame, long micros) =>
        Write(JsonSerializer.Serialize(new { func = "shareFrame", data = frame, micros }));

    string Request(string func, string? name = null, string? args = null)
    {
        var id = Interlocked.Increment(ref lastId);
        return Send(id, JsonSerializer.Serialize(new { id, func, name, args }));
    }

    // Send writes one line to Go and waits for the reply with the given id.
    string Send(long id, string line)
    {
        var reply = new TaskCompletionSource<Message>();
        lock (waiting)
        {
            if (ended)
            {
                throw new InvalidOperationException(stopped);
            }
            waiting.Add(id, reply);
        }
        Write(line);
        var message = reply.Task.GetAwaiter().GetResult();
        if (message.Error != null)
        {
            throw new InvalidOperationException(message.Error);
        }
        return message.Body ?? "";
    }

    void Write(string line)
    {
        lock (process.StandardInput)
        {
            try
            {
                process.StandardInput.WriteLine(line);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                // Go's process has ended or is stopping, so Read is about to fail any reply waited for.
            }
        }
    }

    // Read hands Go's replies to the requests waiting for them, and the rest
    // to onEvent, Press and Frame, until Go's process ends.
    void Read()
    {
        while (process.StandardOutput.ReadLine() is { } line)
        {
            if (Parse(line) is { } message)
            {
                Handle(message);
            }
        }
        OnEnded();
    }

    void Handle(Message message)
    {
        if (message.Topic != null)
        {
            onEvent(message.Topic, message.Body!);
            return;
        }
        if (message.Press != null)
        {
            Press?.Invoke(message.Press);
            return;
        }
        if (message.Frame != null)
        {
            Frame?.Invoke(message.Frame, message.Data!);
            return;
        }
        if (message.Radio != null)
        {
            _ = RunRadio(message.Id, message.Radio);
            return;
        }
        TaskCompletionSource<Message>? reply;
        lock (waiting)
        {
            waiting.Remove(message.Id, out reply);
        }
        reply?.SetResult(message);
    }

    // RunRadio does a Bluetooth op off the reading thread and tells Go when
    // it's done, or why it failed: Go waits for every op it asks for.
    async Task RunRadio(long id, string op)
    {
        string? error = null;
        try
        {
            await radio.Run(op);
        }
        catch (Exception failure)
        {
            error = failure.Message;
        }
        Write(JsonSerializer.Serialize(new { id, func = "radioDone", error }));
    }

    // OnEnded fails the requests still waiting. If Go's process ended while
    // running, Go crashed; the app can't work without it, so it exits too, as
    // it would with Go running inside it.
    void OnEnded()
    {
        bool crashed;
        lock (waiting)
        {
            ended = true;
            crashed = running;
            foreach (var reply in waiting.Values)
            {
                reply.SetException(new InvalidOperationException(stopped));
            }
            waiting.Clear();
        }
        if (crashed)
        {
            Environment.Exit(1); // Go wrote why to stderr
        }
    }

    // Parse reads one line from Go. A line that isn't a message, such as
    // something a library printed to stdout, goes to stderr instead.
    static Message? Parse(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<Message>(line, GoJson.Options);
        }
        catch (JsonException)
        {
            Console.Error.WriteLine(line);
            return null;
        }
    }
}
