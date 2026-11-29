using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Xenon;

// On Windows, xenon registers the keys as a hot key, which Windows gives to
// one app at a time.
static partial class GlobalShortcut
{
    // Take starts the thread that holds the keys, and ends with a problem, or
    // null, once Windows has answered.
    static Task<string?> Take(Action pressed)
    {
        var answered = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => Listen(pressed, answered)) { IsBackground = true, Name = "xenon shortcut" };
        thread.Start();
        return answered.Task;
    }

    // Listen registers the keys and waits for them to be pressed. Windows
    // posts each press, as a WM_HOTKEY message, to the thread that registered
    // the keys, so this thread runs a message loop of its own.
    static void Listen(Action pressed, TaskCompletionSource<string?> answered)
    {
        // NOREPEAT: holding the keys down counts as one press.
        var modifiers = HOT_KEY_MODIFIERS.MOD_ALT | HOT_KEY_MODIFIERS.MOD_SHIFT | HOT_KEY_MODIFIERS.MOD_NOREPEAT;
        if (!PInvoke.RegisterHotKey(HWND.Null, 1, modifiers, (uint)VIRTUAL_KEY.VK_SPACE))
        {
            answered.SetResult(Words.Shortcut.Taken);
            return;
        }
        answered.SetResult(null);
        // GetMessage returns 0 when the thread is told to quit, and -1 on an error.
        while (PInvoke.GetMessage(out var message, HWND.Null, 0, 0).Value > 0)
        {
            if (message.message == PInvoke.WM_HOTKEY)
            {
                pressed();
            }
        }
    }
}
