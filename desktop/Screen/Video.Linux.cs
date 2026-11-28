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

    public static partial async Task<IEncoder> Encode(EncoderSettings settings, Action<byte[], long> frame, CancellationToken cancel)
    {
        if (Gst.ElementFactory.Find("x264enc") == null)
        {
            throw new InvalidOperationException(missing);
        }
        var (source, screen) = await Source(cancel);
        var (width, height) = Fit(screen.Width, screen.Height, settings.Size);
        var pipeline = (Gst.Bin)Gst.Functions.ParseLaunch(
            $"{source} ! videorate skip-to-first=true ! videoconvert ! videoscale ! video/x-raw,format=I420,width={width},height={height},framerate=30/1 ! " +
            $"x264enc name=encoder tune=zerolatency speed-preset=ultrafast key-int-max=60 bitrate={settings.Bitrate / 1000} ! " +
            "video/x-h264,stream-format=byte-stream,alignment=au,profile=constrained-baseline ! appsink name=frames sync=false");
        // pipewiresrc stamps the frames it repeats with the clock's own time,
        // where the others get the running time: with no base time, both agree.
        pipeline.SetStartTime(new Gst.ClockTime(Gst.Constants.CLOCK_TIME_NONE));
        pipeline.SetBaseTime(new Gst.ClockTime(0));
        return new GstEncoder(pipeline, frame);
    }

    // Source is the GStreamer element that captures the screen, and the
    // screen's size in its pixels.
    static async Task<(string Element, Box Screen)> Source(CancellationToken cancel)
    {
        if (!Portal.OnWayland)
        {
            return ("ximagesrc use-damage=false show-pointer=true", X11.Screen());
        }
        var screen = await ScreenStream.Area(cancel);
        var (connection, stream) = await RemoteSession.Use(async session =>
            (await session.ScreenCast.OpenPipeWireRemoteAsync(session.Path, []), session.Stream), cancel);
        var fd = (int)connection.DangerousGetHandle();
        connection.SetHandleAsInvalid();
        // It sends frames only as the screen changes, so a new watcher would wait without the repeats.
        // GNOME stops sending once its buffers don't come back, so each frame is copied and its buffer returned at once.
        return ($"pipewiresrc fd={fd} path={stream} do-timestamp=true keepalive-time=100 always-copy=true", screen);
    }

    public static partial IDecoder Decode(Action<Decoded> picture)
    {
        if (Gst.ElementFactory.Find("avdec_h264") == null)
        {
            throw new InvalidOperationException(missing);
        }
        return new GstDecoder(picture);
    }
}
