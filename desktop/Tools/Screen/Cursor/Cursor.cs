using Avalonia;
using Avalonia.Threading;

namespace Xenon;

// Cursor shows the person where xenon acts: each screen tool calls it once, in screen pixels, before it acts.
static class Cursor
{
    // What was under the cursor is drawn again by the compositor or, without
    // one, by the windows beneath, and neither says when it's done.
    // ponytail: a fixed wait; a redraw that lags longer leaves the cursor in the picture.
    static readonly TimeSpan redrawn = TimeSpan.FromMilliseconds(50);

    // Like every Avalonia window, it is only touched on the UI thread.
    static CursorWindow? window;

    static IDisposable? stopActing;

    // Acting is true while xenon acts where it can't draw its cursor, so its own window can say so.
    public static bool Acting { get; private set; }

    public static event Action? ActingChanged;

    public static Task Tap((int X, int Y) at, TimeSpan hold = default) =>
        GlideThen(at, hold, (_, spot, start) => new Ripple(spot, start, hold));

    public static Task Drag((int X, int Y) from, (int X, int Y) to, TimeSpan duration) =>
        GlideThen(from, duration, (shown, spot, start) => new Trail(spot, shown.ToView(to), start, duration));

    public static Task Scroll((int X, int Y) at, string direction) =>
        GlideThen(at, TimeSpan.Zero, (_, spot, start) => new Arrows(spot, direction, start));

    public static Task Pinch((int X, int Y) at, bool spread) =>
        GlideThen(at, TimeSpan.Zero, (_, spot, start) => new PinchDots(spot, spread, start, CursorLook.ZoomTime));

    // Type shows its caret by the dot, which is at the field xenon clicked before typing.
    public static Task Type() => ShowChip(null);

    public static Task Key(string chord) => ShowChip(chord);

    // GlideThen waits only for the glide, so the action isn't held up by its
    // effect. lasting is how long the action itself holds on, as a long press does.
    static async Task GlideThen((int X, int Y) at, TimeSpan lasting, Func<CursorWindow, Point, TimeSpan, Effect> effect)
    {
        if (!CursorWindow.OverlaysAllowed)
        {
            await GlidePointer(at, lasting);
            return;
        }
        var glide = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var shown = Ready();
            if (shown == null)
            {
                return TimeSpan.Zero;
            }
            shown.MoveOver(at);
            var spot = shown.ToView(at);
            var length = shown.View.GlideTo(spot);
            shown.View.Play(effect(shown, spot, CursorView.Now + length));
            shown.Appear();
            return length;
        });
        await Task.Delay(glide);
    }

    // Where no window may be laid over the others, as on Wayland, the real
    // pointer glides to the spot instead, so the person still sees where xenon goes.
    static async Task GlidePointer((int X, int Y) at, TimeSpan lasting)
    {
        await Dispatcher.UIThread.InvokeAsync(() => ShowActing(lasting));
        if (!CursorWindow.ReduceMotion())
        {
            await Input.Glide(at);
        }
    }

    // ShowActing keeps Acting true long enough for a glide, the action and a moment after.
    static void ShowActing(TimeSpan lasting)
    {
        stopActing?.Dispose();
        stopActing = DispatcherTimer.RunOnce(() => SetActing(false), CursorLook.LongestGlide + lasting + CursorLook.Idle);
        SetActing(true);
    }

    static void SetActing(bool acting)
    {
        if (Acting == acting)
        {
            return;
        }
        Acting = acting;
        ActingChanged?.Invoke();
    }

    // ShowChip shows the chip in the middle of the screen when there is no dot to put it by.
    static async Task ShowChip(string? key)
    {
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (!CursorWindow.OverlaysAllowed)
            {
                ShowActing(TimeSpan.Zero);
                return;
            }
            var shown = Ready();
            if (shown == null)
            {
                return;
            }
            var area = new Size(shown.Width, shown.Height);
            var dot = shown.View.Dot ?? new Point(area.Width / 2, area.Height / 2);
            shown.View.Play(Chip.Beside(dot, key, area, CursorView.Now));
            shown.Appear();
        });
    }

    static CursorWindow? Ready()
    {
        window ??= new CursorWindow();
        if (!window.CanDraw)
        {
            return null;
        }
        window.View.ReduceMotion = CursorWindow.ReduceMotion();
        return window;
    }

    // OutOfSight hides the cursor from a capture that copies the screen as shown, as X11 and GDI do.
    public static async Task<T> OutOfSight<T>(Func<T> capture)
    {
        var hidden = await Dispatcher.UIThread.InvokeAsync(HideForCapture);
        if (!hidden)
        {
            return capture();
        }
        await Task.Delay(redrawn);
        try
        {
            return capture();
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(ShowAfterCapture);
        }
    }

    static bool HideForCapture()
    {
        if (window == null || !window.View.Showing)
        {
            return false;
        }
        window.Vanish();
        return true;
    }

    static void ShowAfterCapture()
    {
        if (window != null && window.View.Showing)
        {
            window.Present();
        }
    }
}
