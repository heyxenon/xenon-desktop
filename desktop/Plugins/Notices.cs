namespace Xenon;

// Notice is one Go asks to show, as its "notify" event says; a notice from a
// chat has no Plugin, so its answer goes nowhere.
record Notice(string Id, string? Plugin, string Title, string Text, string[]? Buttons, string? Reply);

// Notices posts Go's notices as the system's own notifications, with a
// button per label and a reply box where the system shows one; each OS's
// half posts them its own way.
static partial class Notices
{
    // Answer tells the plugin that posted a notice what the person pressed or typed.
    static void Answer(Node node, string? plugin, string? button, string? text)
    {
        if (plugin is not { Length: > 0 } || node.Xenon is not { } xenon)
        {
            return;
        }
        _ = xenon.CallAsync("plugin.answer", new { plugin, button, text });
    }
}
