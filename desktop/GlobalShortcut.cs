namespace Xenon;

// GlobalShortcut is the xenon shortcut, Alt+Shift+Space, which opens xenon
// from any app. Each OS takes the keys its own way, in
// GlobalShortcut.Windows.cs and GlobalShortcut.Linux.cs.
static partial class GlobalShortcut
{
    const string taken = "Another app already uses Alt+Shift+Space, so the xenon shortcut doesn't work.";

    // Problem says why the keys don't reach xenon. It's null while they do,
    // and until Start knows.
    public static string? Problem { get; private set; }

    // Start takes the keys for xenon and calls pressed, on any thread, each
    // time they're pressed. It ends once xenon knows whether it has them.
    public static async Task Start(Action pressed) => Problem = await Take(pressed);
}
