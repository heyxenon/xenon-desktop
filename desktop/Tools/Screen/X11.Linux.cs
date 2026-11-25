using System.Runtime.InteropServices;
using SkiaSharp;

namespace Xenon;

// X11 asks the X server where the active window is and for its pixels, and
// asks the window manager to bring a window to the front. These are the
// pixels input uses, whatever scale the app draws at: a GTK 3 app at 200%
// tells AT-SPI places in half-size pixels.
static partial class X11
{
    const string library = "libX11.so.6";

    // _NET_ACTIVE_WINDOW holds a window id, whose type is XA_WINDOW.
    const nuint windowType = 33;
    // How many values xenon reads from a property, at most.
    const nint mostValues = 4096;
    // A _NET_ACTIVE_WINDOW request is a client message to the root window,
    // which the window manager hears through these two event masks. Its source
    // says the request comes from a taskbar, which window managers obey.
    const int clientMessage = 33;
    // SubstructureNotifyMask | SubstructureRedirectMask
    const nint substructureMasks = (1 << 19) | (1 << 20);
    const nint fromTaskbar = 2;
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

    // Activate asks the window manager to bring the window with this title to
    // the front, as a taskbar does, and says whether a window had that title.
    public static bool Activate(string title)
    {
        lock (turn)
        {
            var root = XDefaultRootWindow(Display());
            var window = WindowIds(root, "_NET_CLIENT_LIST").FirstOrDefault(id => Title(id) == title);
            if (window == 0)
            {
                return false;
            }
            var request = new XClientMessageEvent
            {
                Type = clientMessage,
                Window = window,
                MessageType = XInternAtom(display, "_NET_ACTIVE_WINDOW", onlyIfExists: false),
                Format = 32,
                Source = fromTaskbar,
            };
            XSendEvent(display, root, propagate: false, substructureMasks, ref request);
            XFlush(display);
            return true;
        }
    }

    // ActiveWindowId reads the root window's _NET_ACTIVE_WINDOW, or 0 when it isn't set.
    static nuint ActiveWindowId(nuint root) => WindowIds(root, "_NET_ACTIVE_WINDOW").FirstOrDefault();

    // WindowIds reads a property that holds window ids, such as the root
    // window's _NET_CLIENT_LIST of every window the window manager shows.
    static List<nuint> WindowIds(nuint window, string property)
    {
        var name = XInternAtom(display, property, onlyIfExists: true);
        if (name == 0)
        {
            return [];
        }
        var status = XGetWindowProperty(display, window, name, 0, mostValues, delete: false, windowType,
            out _, out var format, out var count, out _, out var value);
        if (status != 0 || value == 0)
        {
            return [];
        }
        try
        {
            if (format != 32)
            {
                return [];
            }
            var ids = new List<nuint>();
            // Xlib gives 32-bit values as C longs, which are pointer-sized on Linux.
            for (var i = 0; i < (int)count; i++)
            {
                ids.Add((nuint)Marshal.ReadIntPtr(value, i * IntPtr.Size));
            }
            return ids;
        }
        finally
        {
            XFree(value);
        }
    }

    // Title reads a window's _NET_WM_NAME, the title the window manager shows.
    static string Title(nuint window)
    {
        var name = XInternAtom(display, "_NET_WM_NAME", onlyIfExists: true);
        var utf8 = XInternAtom(display, "UTF8_STRING", onlyIfExists: true);
        if (name == 0 || utf8 == 0)
        {
            return "";
        }
        var status = XGetWindowProperty(display, window, name, 0, mostValues, delete: false, utf8,
            out _, out var format, out var count, out _, out var value);
        if (status != 0 || value == 0)
        {
            return "";
        }
        try
        {
            if (format != 8)
            {
                return "";
            }
            return Marshal.PtrToStringUTF8(value, (int)count);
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

    // XClientMessageEvent, as Xlib lays it out within its 192-byte XEvent.
    // Its data is five C longs; a _NET_ACTIVE_WINDOW request uses the first,
    // the source, and leaves the time and the current window at 0.
    [StructLayout(LayoutKind.Sequential, Size = 192)]
    struct XClientMessageEvent
    {
        public int Type;
        public nuint Serial;
        public int SendEvent;
        public nint Display;
        public nuint Window;
        public nuint MessageType;
        public int Format;
        public nint Source;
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

    [LibraryImport(library)]
    private static partial int XSendEvent(nint display, nuint window, [MarshalAs(UnmanagedType.Bool)] bool propagate,
        nint eventMask, ref XClientMessageEvent sent);

    [LibraryImport(library)]
    private static partial int XFlush(nint display);
}
