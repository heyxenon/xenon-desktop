namespace Xenon;

static partial class Video
{
    // GstEncoder runs a capture and x264 pipeline, pulling its frames on a thread of its own.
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
}
