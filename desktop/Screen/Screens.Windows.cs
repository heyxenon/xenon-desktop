using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Xenon;

partial class Screens
{
    // Area is the primary screen in the pixels input uses.
    public static Task<Box> Area() => Task.FromResult(Primary());

    // Primary is the primary screen, the one input and capture use.
    public static Box Primary() => new(0, 0,
        PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSCREEN), PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYSCREEN));

    // Windows asks no permission to make input.
    static bool CanPress => true;
}
