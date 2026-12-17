using System.Text.Json;

namespace Xenon;

// Screens shares this computer's screen with the person's other devices and
// shows theirs: it captures and encodes while Go asks for frames, decodes the
// screens this computer watches, and presses here for the device that
// controls it. The UI shows what it raises.
sealed partial class Screens
{
    readonly Node node;
    readonly Presser presser = new();
    readonly Dictionary<string, Watched> watched = []; // locked: frames come on Go's thread
    IEncoder? encoder;
    EncoderSettings? encoding;
    EncodeNews? lastNews; // Go's latest "encode"
    CancellationTokenSource wanting = new(); // cancelled once Go stops asking for frames
    Bind? attached;

    // Watchers are the devices watching this screen now.
    public string[] Watchers { get; private set; } = [];

    // Problem says why this screen can't be shared, e.g. a missing encoder.
    public string? Problem { get; private set; }

    // Changed comes when the watchers or the problem change.
    public event Action? Changed;

    // Opened comes with each screen this computer starts watching.
    public event Action<Watched>? Opened;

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

    public Task<string?> StopShowing() => Call("stopShowing", new { });

    // StopShowing with why ends every watch because this screen couldn't be
    // captured, and each watcher hears why.
    Task<string?> StopShowing(string why) => Call("stopShowing", new { why });

    public Task<string?> StopControl() => Call("stopControl", new { });

    // Watch opens a device's screen, which shows once its first frame comes.
    public async Task Watch(string device)
    {
        if (Open(device, control: false) is not { } screen)
        {
            return;
        }
        // The long side of the largest picture a watch window shows here.
        if (await Call("watch", new { device, size = 2560 }) is { } why)
        {
            End(device, why);
        }
    }

    Watched? Open(string device, bool control)
    {
        if (attached is not { } xenon)
        {
            return null;
        }
        Watched screen;
        lock (watched)
        {
            if (watched.TryGetValue(device, out var open))
            {
                return open;
            }
            screen = watched[device] = new Watched(xenon, device, control);
        }
        // Go lets go of a watch it ended itself, and may be watching the device anew.
        screen.Closed += async () =>
        {
            if (Forget(screen))
            {
                await screen.Release();
                await Call("unwatch", new { device });
            }
        };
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

    // Forget says whether screen was its device's watch, which it no longer is.
    bool Forget(Watched screen)
    {
        lock (watched)
        {
            return watched.GetValueOrDefault(screen.Device) == screen && watched.Remove(screen.Device);
        }
    }

    // End ends device's watch with why, or null, and lets go of the device,
    // as nothing shows to control. Its window stays to say why, and watching
    // the device again opens a new one.
    void End(string device, string? why)
    {
        if (Find(device) is { } screen && Forget(screen))
        {
            screen.End(why);
            _ = screen.Release();
        }
    }

    void OnFrame(string device, byte[] frame) => Find(device)?.Push(frame);

    void OnEvent(string topic, JsonElement body)
    {
        switch (topic)
        {
            case "encode":
                _ = Encode(body.Deserialize<EncodeNews>(GoJson.Options)!);
                break;
            case "keyframe":
                encoder?.KeyFrame();
                break;
            case "watchers":
                Watchers = body.GetProperty("devices").Deserialize<string[]>() ?? [];
                Changed?.Invoke();
                break;
            case "unwatched":
                End(body.GetProperty("device").GetString()!, body.TryGetProperty("error", out var error) ? error.GetString() : null);
                break;
            case "watchOpened":
                Open(body.GetProperty("device").GetString()!, body.TryGetProperty("control", out var control) && control.GetBoolean());
                break;
            case "released":
                Find(body.GetProperty("target").GetString()!)?.OnReleased(body.TryGetProperty("why", out var why) ? why.GetString() : null);
                break;
        }
    }

    // EncodeNews is Go's "encode" event: on or off, the bitrate, and the
    // long side of the largest picture a watcher shows, if one said.
    sealed record EncodeNews(bool On, int Bitrate, int? Size);

    // Encode starts capturing on the first watcher and stops after the last.
    // A new bitrate retunes the encoder; a new size starts it again at that size.
    async Task Encode(EncodeNews news)
    {
        lastNews = news;
        if (!news.On)
        {
            wanting.Cancel();
            wanting = new();
            encoder?.Dispose();
            (encoder, encoding) = (null, null);
            return;
        }
        var wanted = new EncoderSettings(news.Bitrate, news.Size);
        if (encoder != null && encoding?.Size == wanted.Size)
        {
            encoder.Retune(wanted.Bitrate);
            encoding = wanted;
            return;
        }
        encoder?.Dispose();
        try
        {
            var started = await Video.Encode(wanted, (frame, micros) => attached?.ShareFrame(frame, micros), wanting.Token);
            // Go may have said more while Wayland asked the person to share.
            if (!ReferenceEquals(news, lastNews))
            {
                started.Dispose();
                return;
            }
            encoder = started;
            encoding = wanted;
            Problem = null;
            Changed?.Invoke();
            // On Wayland the portal session the person allowed for the picture lets input in too.
            ShowPresses();
        }
        catch (OperationCanceledException)
        {
            // Go stopped asking for frames while Wayland asked the person to share.
        }
        catch (Exception failure) when (failure is InvalidOperationException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException)
        {
            (encoder, encoding) = (null, null);
            Problem = failure.Message;
            Changed?.Invoke();
            // Without a picture to send, the watchers would wait for nothing.
            await StopShowing(failure.Message);
        }
    }

    // Call answers null, or why Go refused.
    Task<string?> Call(string name, object args) => attached?.CallAsync(name, args) ?? Task.FromResult<string?>(null);
}
