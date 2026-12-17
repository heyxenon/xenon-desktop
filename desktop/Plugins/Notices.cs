namespace Xenon;

// Notice is one Go asks to show, as its "notify" event says. Its title, text,
// labels and hint may be words as JSON; Go knows a button by its label as sent.
sealed record Notice(string Id, string? Plugin, string Title, string Text, string[]? Buttons, string? Reply);

// Notices posts Go's notices as the system's own notifications, with a
// button per label and a reply box where the system shows one; each OS's
// half posts them its own way.
static partial class Notices
{
    // Answer tells Go what the person pressed or typed, even for a notice
    // without a plugin: a drafted reply's Send goes by the notice's ID.
    static void Answer(Node node, string? plugin, string notice, string? button, string? text)
    {
        if (node.Xenon is { } xenon)
        {
            _ = xenon.CallAsync("plugin.answer", new { plugin = plugin ?? "", notice, button, text });
        }
    }
}
