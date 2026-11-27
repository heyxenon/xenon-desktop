namespace Xenon;

static partial class Video
{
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
