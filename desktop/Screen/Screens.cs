using System.Text.Json;

namespace Xenon;

// Screens shares this computer's screen with the person's other devices and
// shows theirs: it captures and encodes while Go asks for frames, decodes the
// screens this computer watches, presses here for the device that controls
// it, and passes the person's answers back to Go. The UI shows what it raises.
sealed partial class Screens
{
    static readonly JsonSerializerOptions web = new(JsonSerializerDefaults.Web);

    readonly Node node;
    readonly Presser presser = new();
    readonly Dictionary<string, Watched> watched = []; // locked: frames come on Go's thread
    IEncoder? encoder;
    EncoderSettings? encoding;
    Bind? attached;

    // Watchers are the devices watching this screen now.
    public string[] Watchers { get; private set; } = [];

    // Changed comes when the watchers change.
    public event Action? Changed;

    // ControlAsked asks the person whether a device may control this
    // computer; ControlUnasked takes that question down.
    public event Action<string>? ControlAsked;

    public event Action<string>? ControlUnasked;

    // Opened comes with each screen this computer starts watching.
    public event Action<Watched>? Opened;

    // Failed says why this screen can't be shared, e.g. a missing encoder.
    public event Action<string>? Failed;

    public Screens(Node node)
    {
        this.node = node;
        node.Started += Attach;
        node.Screened += OnEvent;
        Attach();
    }

    // Each new Bind brings presses and frames, and learns whether this
    // computer can press on itself.
    void Attach()
    {
        if (node.Xenon is not { } xenon || xenon == attached)
        {
            return;
        }
        attached = xenon;
        xenon.Press += presser.Press;
        xenon.Frame += OnFrame;
        ShowPresses();
    }

    // ShowPresses tells Go whether input here works now; call it again once
    // the person allows input.
    public void ShowPresses() => attached?.SetPresses(CanPress);

    public Task<string?> Share(bool on) => Call("share", new { on });

    public Task<string?> StopShowing() => Call("stopShowing", new { });

    public Task<string?> StopControl() => Call("stopControl", new { });

    // Answer is the person's answer to ControlAsked.
    public Task<string?> Answer(string device, bool allow, bool always) => Call("allowControl", new { device, allow, always });

    // Watch opens a device's screen, which shows once it shares.
    public async Task Watch(string device)
    {
        if (Open(device, control: false) is not { } screen)
        {
            return;
        }
        // The long side of the largest picture a watch window shows here.
        if (await Call("watch", new { device, size = 2560 }) is { } why)
        {
            screen.End(why);
        }
    }

    Watched? Open(string device, bool control)
    {
        if (attached is not { } xenon)
        {
            return null;
        }
        lock (watched)
        {
            if (watched.TryGetValue(device, out var open))
            {
                return open;
            }
        }
        var screen = new Watched(xenon, device, control);
        screen.Closed += () =>
        {
            lock (watched)
            {
                watched.Remove(device);
            }
        };
        lock (watched)
        {
            watched[device] = screen;
        }
        Opened?.Invoke(screen);
        return screen;
    }

    Watched? Find(string device)
    {
        lock (watched)
        {
            return watched.GetValueOrDefault(device);
        }
    }

    void OnFrame(string device, byte[] frame) => Find(device)?.Push(frame);

    void OnEvent(string topic, JsonElement body)
    {
        switch (topic)
        {
            case "encode":
                _ = Encode(body.Deserialize<EncodeNews>(web)!);
                break;
            case "keyframe":
                encoder?.KeyFrame();
                break;
            case "watchers":
                Watchers = body.GetProperty("devices").Deserialize<string[]>() ?? [];
                Changed?.Invoke();
                break;
            case "unwatched":
                Find(body.GetProperty("device").GetString()!)?.End(body.TryGetProperty("error", out var error) ? error.GetString() : null);
                break;
            case "watchOpened":
                Open(body.GetProperty("device").GetString()!, body.TryGetProperty("control", out var control) && control.GetBoolean());
                break;
            case "released":
                Find(body.GetProperty("target").GetString()!)?.OnReleased();
                break;
            case "controlAsked":
                ControlAsked?.Invoke(body.GetProperty("device").GetString()!);
                break;
            case "controlUnasked":
                ControlUnasked?.Invoke(body.GetProperty("device").GetString()!);
                break;
        }
    }

    // EncodeNews is Go's "encode" event: on or off, the bitrate, and the
    // long side of the largest picture a watcher shows, if one said.
    record EncodeNews(bool On, int Bitrate, int? Size);

    // Encode starts capturing on the first watcher and stops after the last.
    // A new bitrate retunes the encoder; a new size starts it again at that size.
    async Task Encode(EncodeNews news)
    {
        if (!news.On)
        {
            encoder?.Dispose();
            (encoder, encoding) = (null, null);
            return;
        }
        var wanted = new EncoderSettings(news.Bitrate > 0 ? news.Bitrate : 8_000_000, news.Size);
        if (encoder != null && encoding?.Size == wanted.Size)
        {
            encoder.Retune(wanted.Bitrate);
            encoding = wanted;
            return;
        }
        encoder?.Dispose();
        try
        {
            encoder = await Video.Encode(wanted, (frame, micros) => attached?.ShareFrame(frame, micros));
            encoding = wanted;
        }
        catch (Exception failure) when (failure is InvalidOperationException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException)
        {
            (encoder, encoding) = (null, null);
            Failed?.Invoke(failure.Message);
            // Without a picture to send, the watchers would wait for nothing.
            await StopShowing();
        }
    }

    // Call answers null, or why Go refused.
    async Task<string?> Call(string name, object args)
    {
        if (attached is not { } xenon)
        {
            return null;
        }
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
