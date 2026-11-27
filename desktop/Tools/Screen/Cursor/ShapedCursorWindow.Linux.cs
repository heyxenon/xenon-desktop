using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;

namespace Xenon;

// ShapedCursorWindow shows the cursor under X11 without a compositor: an X window cut to the shape of what the view draws.
sealed class ShapedCursorWindow
{
    // Without blending, a pixel either shows or doesn't, so the half-opaque ones and up make the shape.
    const byte solid = 128;

    readonly nuint window = X11.MakeShapedOverlay();
    bool shown;
    RenderTargetBitmap? frame;
    byte[] pixels = [];

    public void Show()
    {
        X11.MapRaised(window);
        shown = true;
    }

    public void Hide()
    {
        X11.Unmap(window);
        shown = false;
    }

    // Draw renders the view over the screen, cuts the window to what it drew and fills that with its pixels.
    public unsafe void Draw(CursorView view, PixelRect screen, double scaling)
    {
        if (!shown)
        {
            return;
        }
        var size = new Size(screen.Width / scaling, screen.Height / scaling);
        view.Measure(size);
        view.Arrange(new Rect(size));
        if (frame?.PixelSize != screen.Size)
        {
            frame?.Dispose();
            frame = new RenderTargetBitmap(screen.Size, new Vector(96 * scaling, 96 * scaling));
            pixels = new byte[screen.Width * screen.Height * 4];
        }
        frame.Render(view);
        fixed (byte* data = pixels)
        {
            frame.CopyPixels(new PixelRect(screen.Size), (nint)data, pixels.Length, screen.Width * 4);
        }
        var parts = SolidParts(pixels, screen.Width, screen.Height);
        X11.ShowShaped(window, screen.Position, pixels, screen.Width, screen.Height, parts);
    }

    // SolidParts finds the solid pixels as rectangles, joining a row's run to
    // the one above it when they line up, so a straight edge is one rectangle.
    // It also undoes the premultiplied alpha of the pixels it keeps, since
    // nothing blends them with what is beneath.
    static List<PixelRect> SolidParts(byte[] pixels, int width, int height)
    {
        var colours = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
        var parts = new List<PixelRect>();
        var above = new List<(int X, int Width, int Part)>();
        var runs = new List<(int X, int Width, int Part)>();
        for (var y = 0; y < height; y++)
        {
            var row = colours.Slice(y * width, width);
            var x = 0;
            while (x < width)
            {
                // Most of the screen is clear, so skip straight to the next drawn pixel.
                var drawn = row[x..].IndexOfAnyExcept(0u);
                if (drawn < 0)
                {
                    break;
                }
                x += drawn;
                if (!IsSolid(row[x]))
                {
                    x++;
                    continue;
                }
                var start = x;
                while (x < width && IsSolid(row[x]))
                {
                    row[x] = Unpremultiplied(row[x]);
                    x++;
                }
                var part = above.FindIndex(run => run.X == start && run.Width == x - start);
                if (part >= 0)
                {
                    part = above[part].Part;
                    parts[part] = new PixelRect(start, parts[part].Y, x - start, parts[part].Height + 1);
                }
                else
                {
                    part = parts.Count;
                    parts.Add(new PixelRect(start, y, x - start, 1));
                }
                runs.Add((start, x - start, part));
            }
            (above, runs) = (runs, above);
            runs.Clear();
        }
        return parts;
    }

    // A pixel is blue, green, red and alpha from its lowest byte up.
    static bool IsSolid(uint pixel) => pixel >> 24 >= solid;

    static uint Unpremultiplied(uint pixel)
    {
        var alpha = pixel >> 24;
        var blue = (pixel & 0xff) * 255 / alpha;
        var green = (pixel >> 8 & 0xff) * 255 / alpha;
        var red = (pixel >> 16 & 0xff) * 255 / alpha;
        return alpha << 24 | red << 16 | green << 8 | blue;
    }
}
