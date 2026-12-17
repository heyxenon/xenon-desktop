using SkiaSharp;

namespace Xenon;

// Picture is the picture of the screen a tool sends with its result, a JPEG,
// as {"type": "image/jpeg", "data": "<base64>"}. It is made with SkiaSharp,
// which comes with Avalonia.
sealed record Picture(string Type, string Data)
{
    // The longest side and the JPEG quality keep the text in a picture
    // readable while the picture stays small.
    const int longestSide = 1024;
    const int quality = 70;

    // Of makes the picture from a capture, shrunk until its longest side is at most longestSide.
    public static Picture Of(SKBitmap capture)
    {
        var shrink = Math.Min(1.0, (double)longestSide / Math.Max(capture.Width, capture.Height));
        var size = new SKImageInfo((int)(capture.Width * shrink), (int)(capture.Height * shrink));
        using var shrunk = capture.Resize(size, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var jpeg = shrunk.Encode(SKEncodedImageFormat.Jpeg, quality);
        return new("image/jpeg", Convert.ToBase64String(jpeg.AsSpan()));
    }
}
