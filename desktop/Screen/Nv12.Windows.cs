using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Media.MediaFoundation;

namespace Xenon;

static partial class Video
{
    // Nv12 converts between BGRA and NV12 with BT.601's limited range: a byte
    // of brightness per pixel, then a blue and red difference byte per 2x2 block.
    static unsafe class Nv12
    {
        // Layout is where a decoded NV12 picture lies in its buffer: the size
        // to show, and the stride and rows of its padded brightness plane.
        public readonly record struct Layout(int Width, int Height, int Stride, int Rows);

        public static int Length(int width, int height) => width * height * 3 / 2;

        public static Layout LayoutOf(IMFMediaType type)
        {
            type.GetUINT64(PInvoke.MF_MT_FRAME_SIZE, out var size);
            var (width, rows) = ((int)(size >> 32), (int)(uint)size);
            var stride = (int)Mft.UInt32(type, PInvoke.MF_MT_DEFAULT_STRIDE, (uint)width);
            // The decoder pads its frame to whole macroblocks; the aperture is what to show.
            if (Mft.Blob(type, PInvoke.MF_MT_MINIMUM_DISPLAY_APERTURE) is { Length: >= 16 } blob)
            {
                var area = MemoryMarshal.Read<MFVideoArea>(blob);
                return new(area.Area.cx, area.Area.cy, stride, rows);
            }
            return new(width, rows, stride, rows);
        }

        public static void FromBgra(byte* bgra, int width, int height, byte* nv12)
        {
            var chroma = nv12 + width * height;
            for (var y = 0; y < height; y += 2)
            {
                var top = bgra + y * width * 4;
                var bottom = top + width * 4;
                var lumaTop = nv12 + y * width;
                var lumaBottom = lumaTop + width;
                var blueRed = chroma + y / 2 * width;
                for (var x = 0; x < width; x += 2)
                {
                    int b = 0, g = 0, r = 0;
                    Luma(top + x * 4, lumaTop + x, ref b, ref g, ref r);
                    Luma(top + x * 4 + 4, lumaTop + x + 1, ref b, ref g, ref r);
                    Luma(bottom + x * 4, lumaBottom + x, ref b, ref g, ref r);
                    Luma(bottom + x * 4 + 4, lumaBottom + x + 1, ref b, ref g, ref r);
                    (b, g, r) = (b >> 2, g >> 2, r >> 2);
                    blueRed[x] = (byte)(((-38 * r - 74 * g + 112 * b + 128) >> 8) + 128);
                    blueRed[x + 1] = (byte)(((112 * r - 94 * g - 18 * b + 128) >> 8) + 128);
                }
            }
        }

        // Luma writes one pixel's brightness and adds its colour to its block's sums.
        static void Luma(byte* pixel, byte* luma, ref int b, ref int g, ref int r)
        {
            b += pixel[0];
            g += pixel[1];
            r += pixel[2];
            *luma = (byte)(((66 * pixel[2] + 129 * pixel[1] + 25 * pixel[0] + 128) >> 8) + 16);
        }

        // ToDecoded converts a decoded sample to BGRA, or is null when the
        // buffer is shorter than its layout says.
        public static Decoded? ToDecoded(IMFSample sample, Layout layout)
        {
            sample.ConvertToContiguousBuffer(out var buffer);
            try
            {
                buffer.Lock(out var nv12, out _, out var length);
                try
                {
                    if (length < layout.Stride * (layout.Rows + (layout.Rows + 1) / 2))
                    {
                        return null;
                    }
                    var pixels = new byte[layout.Width * layout.Height * 4];
                    ToBgra(nv12, layout, pixels);
                    return new Decoded(layout.Width, layout.Height, pixels);
                }
                finally
                {
                    buffer.Unlock();
                }
            }
            finally
            {
                Mft.Release(buffer);
            }
        }

        static void ToBgra(byte* nv12, Layout layout, byte[] bgra)
        {
            var chroma = nv12 + layout.Stride * layout.Rows;
            fixed (byte* output = bgra)
            {
                for (var y = 0; y < layout.Height; y++)
                {
                    var luma = nv12 + y * layout.Stride;
                    var blueRed = chroma + y / 2 * layout.Stride;
                    var row = output + y * layout.Width * 4;
                    for (var x = 0; x < layout.Width; x++)
                    {
                        var c = 298 * (luma[x] - 16);
                        var d = blueRed[x & ~1] - 128;
                        var e = blueRed[x | 1] - 128;
                        row[x * 4] = Clamp((c + 516 * d + 128) >> 8);
                        row[x * 4 + 1] = Clamp((c - 100 * d - 208 * e + 128) >> 8);
                        row[x * 4 + 2] = Clamp((c + 409 * e + 128) >> 8);
                        row[x * 4 + 3] = 255;
                    }
                }
            }
        }

        static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);
    }
}
