using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Xenon;

partial class CursorWindow
{
    public static bool OverlaysAllowed => true;

    // ReduceMotion reads the "Animation effects" setting.
    public static unsafe bool ReduceMotion()
    {
        BOOL animates = true;
        PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCLIENTAREAANIMATION, 0, &animates, 0);
        return !animates;
    }

    // Layered and transparent lets clicks through, and display affinity keeps the window out of the screen tools' pictures.
    void MakeClickThrough()
    {
        var window = new HWND(TryGetPlatformHandle()!.Handle);
        var style = (WINDOW_EX_STYLE)PInvoke.GetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        style |= WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW;
        PInvoke.SetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, (int)style);
        // A layered window shows nothing until it's given an opacity.
        PInvoke.SetLayeredWindowAttributes(window, new COLORREF(0), 255, LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
        PInvoke.SetWindowDisplayAffinity(window, WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE);
    }

    // Windows always blends see-through windows.
    public bool CanDraw => true;

    // Topmost keeps the window on top once it shows.
    public void Present()
    {
        if (!IsVisible)
        {
            Show();
            // Showing the window resets its extended style, so clicks would land on it and bring xenon to the front.
            MakeClickThrough();
        }
    }

    void Redraw() => View.InvalidateVisual();

    public void Vanish() => Hide();
}
