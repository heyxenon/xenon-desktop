using SkiaSharp;

namespace Xenon;

// ScreenStream takes pictures of the screen xenon shares through its portal
// session, from the session's PipeWire stream, read with GStreamer. The person
// allows that once, with the rest of the session, where the Screenshot portal
// asks again for every picture.
static class ScreenStream
{
    // The stream sends a frame soon after xenon joins it; one that sends none
    // within frameLimit isn't sending.
    static readonly TimeSpan frameLimit = TimeSpan.FromSeconds(5);

    // GStreamer starts once, the first time a picture is taken.
    static ScreenStream()
    {
        Gst.Module.Initialize();
        GstApp.Module.Initialize();
        var arguments = Array.Empty<string>();
        Gst.Functions.Init(ref arguments);
    }

    // The size of the last frame taken, which is the stream's size in pixels.
    static (int Width, int Height)? frameSize;

    // Area is the shared screen in the stream's own pixels, the ones the
    // portal places the pointer in, so the tools take their places across it.
    // The portal's own figure for the stream's size can't be used: GNOME 42 at
    // 150% gives 1712×963 for a stream whose frames, and pointer, are in
    // 2560×1440. So the size comes from a frame, taking one if none has been.
    public static async Task<Box> Area(CancellationToken cancel = default)
    {
        if (frameSize == null)
        {
            // Take one frame to learn the stream's size.
            using var frame = await Picture(cancel);
        }
        var (width, height) = frameSize!.Value;
        return new Box(0, 0, width, height);
    }

    // Picture takes one frame. The portal opens a PipeWire connection that can
    // see the stream; GStreamer's pipewiresrc takes it over and closes it.
    public static async Task<SKBitmap> Picture(CancellationToken cancel = default)
    {
        var (connection, stream) = await RemoteSession.Use(async session =>
            (await session.ScreenCast.OpenPipeWireRemoteAsync(session.Path, []), session.Stream), cancel);
        var fd = (int)connection.DangerousGetHandle();
        connection.SetHandleAsInvalid();
        // Waiting for the frame blocks, so it runs off the caller's thread.
        var frame = await Task.Run(() => Frame(fd, stream));
        frameSize = (frame.Width, frame.Height);
        return frame;
    }

    // Frame joins the stream, takes its first frame in blue, green, red order,
    // and leaves.
    static SKBitmap Frame(int fd, uint stream)
    {
        if (Gst.ElementFactory.Find("pipewiresrc") == null)
        {
            throw new InvalidOperationException(
                "xenon can't see the screen on Wayland: GStreamer's PipeWire plugin isn't installed (gstreamer1.0-pipewire).");
        }
        var pipeline = (Gst.Bin)Gst.Functions.ParseLaunch(
            $"pipewiresrc fd={fd} path={stream} ! videoconvert ! video/x-raw,format=BGRx ! appsink name=frames");
        try
        {
            var frames = (GstApp.AppSink)pipeline.GetByName("frames")!;
            pipeline.SetState(Gst.State.Playing);
            var sample = frames.TryPullSample(new Gst.ClockTime((ulong)frameLimit.TotalNanoseconds))
                ?? throw new InvalidOperationException("The shared screen sent no picture.");
            return Bitmap(sample);
        }
        finally
        {
            pipeline.SetState(Gst.State.Null);
        }
    }

    // Bitmap copies a frame's pixels, whose rows are each its width times four bytes.
    static SKBitmap Bitmap(Gst.Sample sample)
    {
        var format = sample.GetCaps()!.GetStructure(0);
        format.GetInt("width", out var width);
        format.GetInt("height", out var height);
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        sample.GetBuffer()!.Extract(0, bitmap.GetPixelSpan());
        return bitmap;
    }
}
