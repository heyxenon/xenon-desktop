namespace Xenon;

static partial class Video
{
    // GstEncoder runs a capture and x264 pipeline, pulling its frames on a thread of its own.
    sealed class GstEncoder : IEncoder
    {
        readonly Pulled pulled;
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        // Frames are pulled as soon as they're encoded, so the time they come
        // is their capture time, near enough.
        public GstEncoder(Gst.Bin pipeline, Action<byte[], long> frame) =>
            pulled = new Pulled(pipeline, "frames", "screen encoder",
                (_, bytes) => frame(bytes, clock.ElapsedTicks * 1_000_000 / System.Diagnostics.Stopwatch.Frequency));

        // x264enc takes kilobits a second, and a new figure while it runs.
        public void Retune(int bitrate) =>
            pulled.Pipeline.GetByName("encoder")!.SetProperty("bitrate", new GObject.Value((uint)(bitrate / 1000)));

        // An upstream force-key-unit event asks x264enc for a whole picture next.
        public void KeyFrame()
        {
            var ask = Gst.Structure.NewFromString("GstForceKeyUnit, all-headers=(boolean)true");
            if (ask != null)
            {
                pulled.Pipeline.SendEvent(Gst.Event.NewCustom(Gst.EventType.CustomUpstream, ask));
            }
        }

        public void Dispose() => pulled.Dispose();
    }

    // Pulled plays a pipeline and hands each sample its appsink named sink
    // holds, with the sample's bytes, to pulled on a thread of its own, until
    // disposed.
    sealed class Pulled : IDisposable
    {
        readonly CancellationTokenSource stop = new();

        public Gst.Bin Pipeline { get; }

        public Pulled(Gst.Bin pipeline, string sink, string thread, Action<Gst.Sample, byte[]> pulled)
        {
            Pipeline = pipeline;
            pipeline.SetState(Gst.State.Playing);
            var samples = (GstApp.AppSink)pipeline.GetByName(sink)!;
            new Thread(() => Pull(samples, pulled)) { IsBackground = true, Name = thread }.Start();
        }

        void Pull(GstApp.AppSink samples, Action<Gst.Sample, byte[]> pulled)
        {
            while (!stop.IsCancellationRequested)
            {
                using var sample = samples.TryPullSample(new Gst.ClockTime(100_000_000));
                if (sample?.GetBuffer() is { } buffer)
                {
                    var bytes = new byte[buffer.GetSize()];
                    buffer.Extract(0, bytes);
                    pulled(sample, bytes);
                }
            }
        }

        public void Dispose()
        {
            stop.Cancel();
            Pipeline.SetState(Gst.State.Null);
        }
    }
}
