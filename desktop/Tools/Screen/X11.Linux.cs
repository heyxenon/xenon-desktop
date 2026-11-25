using System.Runtime.InteropServices;
using SkiaSharp;

namespace Xenon;

// X11 asks the X server where the active window is and for its pixels. These
// are the pixels input uses, whatever scale the app draws at: a GTK 3 app at
// 200% tells AT-SPI places in half-size pixels.
static partial class X11
{
    const string library = "libX11.so.6";

    // _NET_ACTIVE_WINDOW holds a window id, whose type is XA_WINDOW.
    const nuint windowType = 33;
    // XGetImage's whole-pixel format, and its mask that keeps every bit plane.
    const int zPixmap = 2;
    static readonly nuint allPlanes = nuint.MaxValue;

    // Xlib calls on one connection mustn't overlap, so they take turns. An X
    // error doesn't end xenon: Avalonia's X11 error handler, set at startup,
    // turns it into a failed call.
    static readonly Lock turn = new();
    static nint display;

    // ActiveWindow is where the window manager's active window is, or null when there is none.
    public static Box? ActiveWindow()
    {
        lock (turn)
        {
            var root = XDefaultRootWindow(Display());
            var window = ActiveWindowId(root);
            if (window == 0)
            {
                return null;
            }
            if (XGetGeometry(display, window, out _, out _, out _, out var width, out var height, out _, out _) == 0)
            {
                return null;
            }
            // The geometry's place is within the window's parent; the place on screen comes from translating its corner.
            if (XTranslateCoordinates(display, window, root, 0, 0, out var x, out var y, out _) == 0)
            {
                return null;
            }
            return new Box(x, y, (int)width, (int)height);
        }
    }

    // Capture copies the pixels in the box from the screen, leaving out any part that is off it.
    public static SKBitmap Capture(Box box)
    {
        lock (turn)
        {
            var root = XDefaultRootWindow(Display());
            XGetGeometry(display, root, out _, out _, out _, out var screenWidth, out var screenHeight, out _, out _);
            var left = Math.Max(box.X, 0);
            var top = Math.Max(box.Y, 0);
            var width = Math.Min(box.X + box.Width, (int)screenWidth) - left;
            var height = Math.Min(box.Y + box.Height, (int)screenHeight) - top;
            if (width <= 0 || height <= 0)
            {
                throw new InvalidOperationException("The window in front is off the screen.");
            }
            var image = XGetImage(display, root, left, top, (uint)width, (uint)height, allPlanes, zPixmap);
            if (image == 0)
            {
                throw new InvalidOperationException("The X server gave no picture of the window in front.");
            }
            try
            {
                return Pixels(Marshal.PtrToStructure<XImage>(image));
            }
            finally
            {
                XDestroyImage(image);
            }
        }
    }

    // Pixels copies an image's rows into a bitmap. A 24-bit screen gives
    // 32-bit pixels in blue, green, red order, with a spare fourth byte.
    static unsafe SKBitmap Pixels(XImage image)
    {
        if (image.BitsPerPixel != 32)
        {
            throw new InvalidOperationException("The screen's colour depth isn't one xenon reads.");
        }
        var info = new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        var bitmap = new SKBitmap(info);
        var rowBytes = image.Width * 4;
        for (var row = 0; row < image.Height; row++)
        {
            var from = (byte*)image.Data + row * image.BytesPerLine;
            var to = (byte*)bitmap.GetPixels() + row * bitmap.RowBytes;
            Buffer.MemoryCopy(from, to, rowBytes, rowBytes);
        }
        return bitmap;
    }

    // ActiveWindowId reads the root window's _NET_ACTIVE_WINDOW, or 0 when it isn't set.
    static nuint ActiveWindowId(nuint root)
    {
        var name = XInternAtom(display, "_NET_ACTIVE_WINDOW", onlyIfExists: true);
        if (name == 0)
        {
            return 0;
        }
        var status = XGetWindowProperty(display, root, name, 0, 1, delete: false, windowType,
            out _, out var format, out var count, out _, out var value);
        if (status != 0 || value == 0)
        {
            return 0;
        }
        try
        {
            // Xlib gives 32-bit properties as C longs, which are pointer-sized on Linux.
            if (format != 32 || count != 1)
            {
                return 0;
            }
            return (nuint)Marshal.ReadIntPtr(value);
        }
        finally
        {
            XFree(value);
        }
    }

    // Display is xenon's own connection to the X server, opened on first use from $DISPLAY.
    static nint Display()
    {
        if (display == 0)
        {
            display = XOpenDisplay(0);
        }
        if (display == 0)
        {
            throw new InvalidOperationException("Xenon can't reach the X server.");
        }
        return display;
    }

    // XImage's first fields, as Xlib lays them out.
    [StructLayout(LayoutKind.Sequential)]
    struct XImage
    {
        public int Width;
        public int Height;
        public int XOffset;
        public int Format;
        public nint Data;
        public int ByteOrder;
        public int BitmapUnit;
        public int BitmapBitOrder;
        public int BitmapPad;
        public int Depth;
        public int BytesPerLine;
        public int BitsPerPixel;
    }

    [LibraryImport(library)]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport(library)]
    private static partial nuint XDefaultRootWindow(nint display);

    [LibraryImport(library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nuint XInternAtom(nint display, string name, [MarshalAs(UnmanagedType.Bool)] bool onlyIfExists);

    [LibraryImport(library)]
    private static partial int XGetWindowProperty(nint display, nuint window, nuint property, nint offset, nint length,
        [MarshalAs(UnmanagedType.Bool)] bool delete, nuint type, out nuint actualType, out int format, out nuint count,
        out nuint bytesAfter, out nint value);

    [LibraryImport(library)]
    private static partial int XGetGeometry(nint display, nuint drawable, out nuint root, out int x, out int y,
        out uint width, out uint height, out uint border, out uint depth);

    [LibraryImport(library)]
    private static partial int XTranslateCoordinates(nint display, nuint from, nuint to, int x, int y,
        out int toX, out int toY, out nuint child);

    [LibraryImport(library)]
    private static partial nint XGetImage(nint display, nuint drawable, int x, int y, uint width, uint height,
        nuint planeMask, int format);

    [LibraryImport(library)]
    private static partial int XDestroyImage(nint image);

    [LibraryImport(library)]
    private static partial int XFree(nint data);
}
