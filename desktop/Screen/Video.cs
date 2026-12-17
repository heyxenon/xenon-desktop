namespace Xenon;

// Video turns this computer's screen into H.264 for the devices watching it,
// and a watched screen's H.264 back into pictures. Each platform does it its
// own way, in Video.Linux.cs and Video.Windows.cs.
static partial class Video
{
    // Encode captures the screen and encodes it until disposed, calling frame
    // on a thread of its own with each frame, H.264 in Annex B, and its time
    // in microseconds. Cancel stops it waiting for the person to share the screen.
    public static partial Task<IEncoder> Encode(EncoderSettings settings, Action<byte[], long> frame, CancellationToken cancel);

    // Decode turns frames pushed to it into pictures, calling picture on a
    // thread of its own.
    public static partial IDecoder Decode(Action<Decoded> picture);

    // Fit is the size to encode a screen at: its own, or scaled down so its
    // long side is at most size. H.264 takes only even sides.
    public static (int Width, int Height) Fit(int width, int height, int? size)
    {
        var scale = size is { } most && Math.Max(width, height) > most ? (double)most / Math.Max(width, height) : 1;
        return ((int)(width * scale) & ~1, (int)(height * scale) & ~1);
    }
}

// EncoderSettings is what Go's "encode" event asks for: bits a second, and the long
// side of the largest picture a watcher shows, if one said.
sealed record EncoderSettings(int Bitrate, int? Size);

// Decoded is a frame decoded to pixels, in blue, green, red, alpha order, a row after another.
sealed record Decoded(int Width, int Height, byte[] Pixels);

interface IEncoder : IDisposable
{
    // Retune takes a new bitrate while encoding.
    void Retune(int bitrate);

    // KeyFrame makes the next frame a whole picture, for a watcher that lost one.
    void KeyFrame();
}

interface IDecoder : IDisposable
{
    void Push(byte[] frame);
}
