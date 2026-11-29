namespace Xenon;

// On Windows, GDI copies the screen and Media Foundation's own H.264 encoder
// and decoder do the video, with the colour conversion done here.
static partial class Video
{
    public static partial Task<IEncoder> Encode(EncoderSettings settings, Action<byte[], long> frame, CancellationToken cancel) =>
        ScreenEncoder.Start(settings, frame);

    public static partial IDecoder Decode(Action<Decoded> picture) => new H264Decoder(picture);

    const int framesPerSecond = 30;
}
