namespace Xenon;

// On Linux GStreamer does it: the portal's PipeWire stream on Wayland, or the
// X screen, through x264 into H.264, and libav's decoder back to pictures.
static partial class Video
{
    // x264 and libav's decoder come in GStreamer plugin sets not every
    // desktop installs.
    const string missing = "Seeing screens needs GStreamer's H.264 plugins: gstreamer1.0-plugins-ugly and gstreamer1.0-libav.";

    static Video()
    {
        Gst.Module.Initialize();
        GstApp.Module.Initialize();
        var arguments = Array.Empty<string>();
        Gst.Functions.Init(ref arguments);
    }

    public static partial async Task<IEncoder> Encode(EncoderSettings settings, Action<byte[], long> frame)
    {
        if (Gst.ElementFactory.Find("x264enc") == null)
        {
            throw new InvalidOperationException(missing);
        }
        var (source, screen) = await Source();
        var (width, height) = Fit(screen.Width, screen.Height, settings.Size);
        var pipeline = (Gst.Bin)Gst.Functions.ParseLaunch(
            $"{source} ! videoconvert ! videoscale ! video/x-raw,format=I420,width={width},height={height},framerate=30/1 ! " +
            $"x264enc name=encoder tune=zerolatency speed-preset=ultrafast key-int-max=60 bitrate={settings.Bitrate / 1000} ! " +
            "video/x-h264,stream-format=byte-stream,alignment=au,profile=constrained-baseline ! appsink name=frames sync=false");
        return new GstEncoder(pipeline, frame);
    }

    // Source is the GStreamer element that captures the screen, and the
    // screen's size in its pixels.
    static async Task<(string Element, Box Screen)> Source()
    {
        if (!Portal.OnWayland)
        {
            return ("ximagesrc use-damage=false show-pointer=true", X11.Screen());
        }
        var screen = await ScreenStream.Area();
        var (connection, stream) = await RemoteSession.Use(async session =>
            (await session.ScreenCast.OpenPipeWireRemoteAsync(session.Path, []), session.Stream));
        var fd = (int)connection.DangerousGetHandle();
        connection.SetHandleAsInvalid();
        return ($"pipewiresrc fd={fd} path={stream} do-timestamp=true", screen);
    }

    public static partial IDecoder Decode(Action<Decoded> picture)
    {
        if (Gst.ElementFactory.Find("avdec_h264") == null)
        {
            throw new InvalidOperationException(missing);
        }
        return new GstDecoder(picture);
    }

    sealed class GstEncoder : IEncoder
    {
        readonly Gst.Bin pipeline;
        readonly CancellationTokenSource stop = new();
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        public GstEncoder(Gst.Bin pipeline, Action<byte[], long> frame)
        {
            this.pipeline = pipeline;
            pipeline.SetState(Gst.State.Playing);
            var frames = (GstApp.AppSink)pipeline.GetByName("frames")!;
            new Thread(() => Pull(frames, frame)) { IsBackground = true, Name = "screen encoder" }.Start();
        }

        // x264enc takes kilobits a second, and a new figure while it runs.
        public void Retune(int bitrate) =>
            pipeline.GetByName("encoder")!.SetProperty("bitrate", new GObject.Value((uint)(bitrate / 1000)));

        // An upstream force-key-unit event asks x264enc for a whole picture next.
        public void KeyFrame()
        {
            var ask = Gst.Structure.NewFromString("GstForceKeyUnit, all-headers=(boolean)true");
            if (ask != null)
            {
                pipeline.SendEvent(Gst.Event.NewCustom(Gst.EventType.CustomUpstream, ask));
            }
        }

        // Frames are pulled as soon as they're encoded, so the time they come
        // is their capture time, near enough.
        void Pull(GstApp.AppSink frames, Action<byte[], long> frame)
        {
            while (!stop.IsCancellationRequested)
            {
                using var sample = frames.TryPullSample(new Gst.ClockTime(100_000_000));
                if (sample?.GetBuffer() is { } buffer)
                {
                    var bytes = new byte[buffer.GetSize()];
                    buffer.Extract(0, bytes);
                    frame(bytes, clock.ElapsedTicks * 1_000_000 / System.Diagnostics.Stopwatch.Frequency);
                }
            }
        }

        public void Dispose()
        {
            stop.Cancel();
            pipeline.SetState(Gst.State.Null);
        }
    }

    sealed class GstDecoder : IDecoder
    {
        readonly Gst.Bin pipeline;
        readonly GstApp.AppSrc frames;
        readonly CancellationTokenSource stop = new();

        public GstDecoder(Action<Decoded> picture)
        {
            pipeline = (Gst.Bin)Gst.Functions.ParseLaunch(
                "appsrc name=frames is-live=true format=time caps=video/x-h264,stream-format=byte-stream,alignment=au ! " +
                "h264parse ! avdec_h264 ! videoconvert ! video/x-raw,format=BGRA ! appsink name=pictures sync=false max-buffers=2 drop=true");
            frames = (GstApp.AppSrc)pipeline.GetByName("frames")!;
            pipeline.SetState(Gst.State.Playing);
            var pictures = (GstApp.AppSink)pipeline.GetByName("pictures")!;
            new Thread(() => Pull(pictures, picture)) { IsBackground = true, Name = "screen decoder" }.Start();
        }

        // GStreamer frees a wrapped buffer's memory itself, so it gets a copy.
        public void Push(byte[] frame) => frames.PushBuffer(Gst.Buffer.NewMemdup(frame));

        void Pull(GstApp.AppSink pictures, Action<Decoded> picture)
        {
            while (!stop.IsCancellationRequested)
            {
                using var sample = pictures.TryPullSample(new Gst.ClockTime(100_000_000));
                if (sample?.GetBuffer() is not { } buffer)
                {
                    continue;
                }
                var format = sample.GetCaps()!.GetStructure(0);
                format.GetInt("width", out var width);
                format.GetInt("height", out var height);
                var pixels = new byte[buffer.GetSize()];
                buffer.Extract(0, pixels);
                picture(new Decoded(width, height, pixels));
            }
        }

        public void Dispose()
        {
            stop.Cancel();
            pipeline.SetState(Gst.State.Null);
        }
    }
}
