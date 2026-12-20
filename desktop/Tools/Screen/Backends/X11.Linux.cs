using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using SkiaSharp;

namespace Xenon;

// X11 asks the X server where the active window is and for its pixels, and
// asks the window manager to bring a window to the front. These are the
// pixels input uses, whatever scale the app draws at: a GTK 3 app at 200%
// tells AT-SPI places in half-size pixels. It also grabs the keys of the
// xenon shortcut, floats xenon's cursor window over the others, and announces
// the apps xenon opens, so they may take the front.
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
    // The shortcut's keys and grab, from X11/X.h and X11/keysymdef.h.
    const nuint spaceKeysym = 0x20;
    const uint shiftMask = 1;
    const uint capsLockMask = 2;
    const uint altMask = 8;
    const uint numLockMask = 16;
    const int grabModeAsync = 1;
    const int keyPress = 2;
    const byte badAccess = 10;
    // An input shape set to no rectangles takes no clicks, and a bounding shape so set shows nothing.
    const nuint overrideRedirectBit = 1 << 9;
    const string shapeLibrary = "libXext.so.6";
    const int shapeBounding = 0;
    const int shapeInput = 2;
    // A window or visual made as its parent's: XCreateWindow's CopyFromParent.
    const int copyFromParent = 0;
    const uint inputOutput = 1;
    // The shaped cursor's pixels are 32 bits each, which a 24-bit screen takes.
    const int trueColourDepth = 24;
    const int shapeSet = 0;
    const int unsorted = 0;
    // A startup notification is sent in client messages of 20 bytes each,
    // with PropertyChangeMask; the X server tells the time by a property change.
    const int startupPiece = 20;
    const nint propertyChangeMask = 1 << 22;
    const nuint eventMaskBit = 1 << 11;
    const uint inputOnly = 2;
    const nuint stringType = 31;
    const int propModeReplace = 0;

    // Xlib calls on one connection mustn't overlap, so they take turns. An X
    // error doesn't end xenon: Avalonia's X11 error handler, set at startup,
    // turns it into a failed call.
    static readonly Lock turn = new();
    static nint display;

    // Screen is the whole X screen, the root window's size.
    public static Box Screen()
    {
        lock (turn)
        {
            var (width, height) = RootSize(XDefaultRootWindow(Display()));
            return new Box(0, 0, (int)width, (int)height);
        }
    }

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
            var (screenWidth, screenHeight) = RootSize(root);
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

    // StartupId announces that xenon starts an app, as a startup notification
    // stamped with the X server's time now, and returns its id. The app hands
    // the id back as its activation token, and the window manager lets it take
    // the front, since the person asked for it after their last click.
    public static string StartupId()
    {
        lock (turn)
        {
            var root = XDefaultRootWindow(Display());
            var attributes = new XSetWindowAttributes { OverrideRedirect = 1, EventMask = propertyChangeMask };
            var window = XCreateWindow(display, root, -1, -1, 1, 1, 0, copyFromParent, inputOnly, copyFromParent,
                overrideRedirectBit | eventMaskBit, ref attributes);
            try
            {
                var time = ServerTime(window);
                var id = $"xenon-{Environment.ProcessId}-_TIME{time}";
                Broadcast(root, window, $"new: ID={id} NAME=xenon SCREEN={XDefaultScreen(display)} TIMESTAMP={time}");
                return id;
            }
            finally
            {
                XDestroyWindow(display, window);
                XFlush(display);
            }
        }
    }

    // ServerTime is the X server's time now, which it gives with the change of
    // a property on window, which watches its property changes.
    static nuint ServerTime(nuint window)
    {
        byte[] any = [0];
        XChangeProperty(display, window, XInternAtom(display, "_XENON_TIME", onlyIfExists: false), stringType, 8, propModeReplace, any, 1);
        XWindowEvent(display, window, propertyChangeMask, out var changed);
        return changed.Time;
    }

    // Broadcast sends a startup notification message to the window manager,
    // ending in a zero byte, in pieces: _NET_STARTUP_INFO_BEGIN, then _NET_STARTUP_INFO.
    static void Broadcast(nuint root, nuint window, string message)
    {
        var begin = XInternAtom(display, "_NET_STARTUP_INFO_BEGIN", onlyIfExists: false);
        var more = XInternAtom(display, "_NET_STARTUP_INFO", onlyIfExists: false);
        var bytes = Encoding.UTF8.GetBytes(message + '\0');
        var dataAt = (int)Marshal.OffsetOf<XClientMessageEvent>(nameof(XClientMessageEvent.Source));
        for (var at = 0; at < bytes.Length; at += startupPiece)
        {
            var piece = new XClientMessageEvent { Type = clientMessage, Window = window, MessageType = at == 0 ? begin : more, Format = 8 };
            var data = MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref piece, 1))[dataAt..];
            bytes.AsSpan(at, Math.Min(startupPiece, bytes.Length - at)).CopyTo(data);
            XSendEvent(display, root, propagate: false, propertyChangeMask, ref piece);
        }
    }

    // GrabShortcut grabs Alt+Shift+Space for the xenon shortcut and says
    // whether the X server gave xenon the keys. The grab is on a connection of
    // its own, which a thread then waits on, calling pressed for each press.
    public static bool GrabShortcut(Action pressed)
    {
        var keys = XOpenDisplay(0);
        if (keys == 0)
        {
            throw new InvalidOperationException("xenon can't reach the X server.");
        }
        if (!Grab(keys))
        {
            XCloseDisplay(keys);
            return false;
        }
        var thread = new Thread(() => WaitForPresses(keys, pressed)) { IsBackground = true, Name = "xenon shortcut" };
        thread.Start();
        return true;
    }

    // The X server refuses keys that another app holds with a BadAccess
    // error, which goes to the process's one error handler. So while xenon
    // grabs, it puts in its own handler. Avalonia's and SharpHook's own
    // connections can raise errors meanwhile, since they don't take the turn,
    // so the handler counts only errors on grabbing, the connection that
    // grabs, and hands the rest to the handler it replaced.
    static nint grabbing;
    static bool grabRefused;
    static unsafe delegate* unmanaged[Cdecl]<nint, XErrorEvent*, int> replacedHandler;

    // Grab grabs the keys with Caps Lock and Num Lock each on and off, since a
    // grab matches its modifiers exactly.
    static unsafe bool Grab(nint keys)
    {
        lock (turn)
        {
            var root = XDefaultRootWindow(keys);
            var space = XKeysymToKeycode(keys, spaceKeysym);
            grabbing = keys;
            grabRefused = false;
            replacedHandler = XSetErrorHandler(&OnGrabError);
            foreach (var locks in (uint[])[0, capsLockMask, numLockMask, capsLockMask | numLockMask])
            {
                XGrabKey(keys, space, altMask | shiftMask | locks, root, ownerEvents: false, grabModeAsync, grabModeAsync);
            }
            // XSync returns once the X server has handled the grabs, so any error has arrived.
            XSync(keys, discard: false);
            XSetErrorHandler(replacedHandler);
            return !grabRefused;
        }
    }

    // OnGrabError notes a BadAccess error on the grabbing connection, the X
    // server's answer to a grab of keys that another app holds.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static unsafe int OnGrabError(nint display, XErrorEvent* error)
    {
        if (display != grabbing)
        {
            return replacedHandler == null ? 0 : replacedHandler(display, error);
        }
        if (error->ErrorCode == badAccess)
        {
            grabRefused = true;
        }
        return 0;
    }

    // WaitForPresses waits for the grabbed keys for as long as xenon runs.
    static void WaitForPresses(nint keys, Action pressed)
    {
        while (true)
        {
            XNextEvent(keys, out var happened);
            if (happened.Type == keyPress)
            {
                pressed();
            }
        }
    }

    // MakeOverlay must run before the window is first shown; override-redirect keeps the window manager from focusing or listing it.
    public static void MakeOverlay(nuint window)
    {
        lock (turn)
        {
            var attributes = new XSetWindowAttributes { OverrideRedirect = 1 };
            XChangeWindowAttributes(Display(), window, overrideRedirectBit, ref attributes);
            XShapeCombineRectangles(display, window, shapeInput, 0, 0, 0, 0, shapeSet, unsorted);
            XFlush(display);
        }
    }

    public static void Raise(nuint window)
    {
        lock (turn)
        {
            XRaiseWindow(Display(), window);
            XFlush(display);
        }
    }

    // CanShape says whether the screen takes the shaped cursor's pixels as they are.
    public static bool CanShape()
    {
        lock (turn)
        {
            return XDefaultDepth(Display(), XDefaultScreen(display)) == trueColourDepth;
        }
    }

    // MakeShapedOverlay makes a click-through window over every screen that
    // shows nothing until ShowShaped cuts it to shape. With no background, the
    // parts it uncovers show the screen as it was rather than a colour.
    public static nuint MakeShapedOverlay()
    {
        nuint window;
        lock (turn)
        {
            var root = XDefaultRootWindow(Display());
            var (width, height) = RootSize(root);
            var attributes = new XSetWindowAttributes();
            window = XCreateWindow(display, root, 0, 0, width, height, 0, copyFromParent, inputOutput, copyFromParent, 0, ref attributes);
            XShapeCombineRectangles(display, window, shapeBounding, 0, 0, 0, 0, shapeSet, unsorted);
        }
        MakeOverlay(window);
        return window;
    }

    public static void MapRaised(nuint window)
    {
        lock (turn)
        {
            XMapRaised(Display(), window);
            XFlush(display);
        }
    }

    public static void Unmap(nuint window)
    {
        lock (turn)
        {
            XUnmapWindow(Display(), window);
            XFlush(display);
        }
    }

    // ShowShaped cuts the window to parts of a picture placed at on the
    // screen, then fills those parts from the picture, whose pixels are blue,
    // green, red and a spare byte, as a 24-bit screen takes them.
    public static unsafe void ShowShaped(nuint window, PixelPoint at, byte[] picture, int width, int height, List<PixelRect> parts)
    {
        lock (turn)
        {
            var shape = new XRectangle[parts.Count];
            for (var i = 0; i < parts.Count; i++)
            {
                shape[i] = new XRectangle((short)parts[i].X, (short)parts[i].Y, (ushort)parts[i].Width, (ushort)parts[i].Height);
            }
            fixed (XRectangle* rectangles = shape)
            fixed (byte* data = picture)
            {
                XShapeCombineRectangles(Display(), window, shapeBounding, at.X, at.Y, (nint)rectangles, shape.Length, shapeSet, unsorted);
                var screen = XDefaultScreen(display);
                var image = XCreateImage(display, XDefaultVisual(display, screen), trueColourDepth, zPixmap, 0, (nint)data, (uint)width, (uint)height, 32, width * 4);
                var pen = XDefaultGC(display, screen);
                foreach (var part in parts)
                {
                    XPutImage(display, window, pen, image, part.X, part.Y, at.X + part.X, at.Y + part.Y, (uint)part.Width, (uint)part.Height);
                }
                // XFree frees the image's description only; the pixels stay the caller's.
                XFree(image);
                XFlush(display);
            }
        }
    }

    // RootSize is the root window's size, the whole X screen. The caller holds turn.
    static (uint Width, uint Height) RootSize(nuint root)
    {
        XGetGeometry(display, root, out _, out _, out _, out var width, out var height, out _, out _);
        return (width, height);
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
            throw new InvalidOperationException("xenon can't reach the X server.");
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

    // XSetWindowAttributes, as Xlib lays it out; only the fields a call's mask names are read.
    [StructLayout(LayoutKind.Sequential)]
    struct XSetWindowAttributes
    {
        public nuint BackgroundPixmap;
        public nuint BackgroundPixel;
        public nuint BorderPixmap;
        public nuint BorderPixel;
        public int BitGravity;
        public int WinGravity;
        public int BackingStore;
        public nuint BackingPlanes;
        public nuint BackingPixel;
        public int SaveUnder;
        public nint EventMask;
        public nint DoNotPropagateMask;
        public int OverrideRedirect;
        public nuint Colormap;
        public nuint Cursor;
    }

    [StructLayout(LayoutKind.Sequential)]
    record struct XRectangle(short X, short Y, ushort Width, ushort Height);

    // XPropertyEvent, as Xlib lays it out within its 192-byte XEvent.
    [StructLayout(LayoutKind.Sequential, Size = 192)]
    struct XPropertyEvent
    {
        public int Type;
        public nuint Serial;
        public int SendEvent;
        public nint Display;
        public nuint Window;
        public nuint Atom;
        public nuint Time;
        public int State;
    }

    // XEvent is a 192-byte union whose first field is the event's type.
    [StructLayout(LayoutKind.Sequential, Size = 192)]
    struct XEvent
    {
        public int Type;
    }

    // XErrorEvent's first fields, as Xlib lays them out.
    [StructLayout(LayoutKind.Sequential)]
    struct XErrorEvent
    {
        public int Type;
        public nint Display;
        public nuint ResourceId;
        public nuint Serial;
        public byte ErrorCode;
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

    [LibraryImport(library)]
    private static partial int XCloseDisplay(nint display);

    [LibraryImport(library)]
    private static partial byte XKeysymToKeycode(nint display, nuint keysym);

    [LibraryImport(library)]
    private static partial int XGrabKey(nint display, int keycode, uint modifiers, nuint grabWindow,
        [MarshalAs(UnmanagedType.Bool)] bool ownerEvents, int pointerMode, int keyboardMode);

    [LibraryImport(library)]
    private static partial int XSync(nint display, [MarshalAs(UnmanagedType.Bool)] bool discard);

    [LibraryImport(library)]
    private static partial int XNextEvent(nint display, out XEvent happened);

    [LibraryImport(library)]
    private static unsafe partial delegate* unmanaged[Cdecl]<nint, XErrorEvent*, int> XSetErrorHandler(
        delegate* unmanaged[Cdecl]<nint, XErrorEvent*, int> handler);

    [LibraryImport(library)]
    private static partial int XChangeWindowAttributes(nint display, nuint window, nuint mask, ref XSetWindowAttributes attributes);

    [LibraryImport(library)]
    private static partial int XRaiseWindow(nint display, nuint window);

    [LibraryImport(shapeLibrary)]
    private static partial void XShapeCombineRectangles(nint display, nuint window, int kind, int x, int y,
        nint rectangles, int count, int operation, int ordering);

    [LibraryImport(library)]
    private static partial nuint XCreateWindow(nint display, nuint parent, int x, int y, uint width, uint height, uint border,
        int depth, uint kind, nint visual, nuint mask, ref XSetWindowAttributes attributes);

    [LibraryImport(library)]
    private static partial int XMapRaised(nint display, nuint window);

    [LibraryImport(library)]
    private static partial int XDestroyWindow(nint display, nuint window);

    [LibraryImport(library)]
    private static partial int XChangeProperty(nint display, nuint window, nuint property, nuint type, int format, int mode,
        byte[] data, int count);

    [LibraryImport(library)]
    private static partial int XWindowEvent(nint display, nuint window, nint eventMask, out XPropertyEvent happened);

    [LibraryImport(library)]
    private static partial int XUnmapWindow(nint display, nuint window);

    [LibraryImport(library)]
    private static partial int XDefaultScreen(nint display);

    [LibraryImport(library)]
    private static partial int XDefaultDepth(nint display, int screen);

    [LibraryImport(library)]
    private static partial nint XDefaultVisual(nint display, int screen);

    [LibraryImport(library)]
    private static partial nint XDefaultGC(nint display, int screen);

    [LibraryImport(library)]
    private static partial nint XCreateImage(nint display, nint visual, uint depth, int format, int offset, nint data,
        uint width, uint height, int pad, int bytesPerLine);

    [LibraryImport(library)]
    private static partial int XPutImage(nint display, nuint drawable, nint gc, nint image, int fromX, int fromY,
        int toX, int toY, uint width, uint height);
}
