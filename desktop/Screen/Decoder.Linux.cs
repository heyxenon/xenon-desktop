namespace Xenon;

static partial class Video
{
    sealed class GstDecoder : IDecoder
    {
        readonly Pulled pulled;
        readonly GstApp.AppSrc frames;

        public GstDecoder(Action<Decoded> picture)
        {
            var pipeline = (Gst.Bin)Gst.Functions.ParseLaunch(
                "appsrc name=frames is-live=true format=time caps=video/x-h264,stream-format=byte-stream,alignment=au ! " +
                "avdec_h264 ! videoconvert ! video/x-raw,format=BGRA ! appsink name=pictures sync=false max-buffers=2 drop=true");
            frames = (GstApp.AppSrc)pipeline.GetByName("frames")!;
            pulled = new Pulled(pipeline, "pictures", "screen decoder", (sample, pixels) =>
            {
                var format = sample.GetCaps()!.GetStructure(0);
                format.GetInt("width", out var width);
                format.GetInt("height", out var height);
                picture(new Decoded(width, height, pixels));
            });
        }

        // GStreamer frees a wrapped buffer's memory itself, so it gets a copy.
        public void Push(byte[] frame) => frames.PushBuffer(Gst.Buffer.NewMemdup(frame));

        public void Dispose() => pulled.Dispose();
    }
}
