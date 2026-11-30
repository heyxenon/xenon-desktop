namespace Xenon;

// Notice is one Go asks to show, as its "notify" event says; a notice from a
// chat has no Plugin, so its answer goes nowhere.
record Notice(string Id, string? Plugin, string Title, string Text, string[]? Buttons, string? Reply)
{
    // Answer tells the plugin that posted it what the person pressed or typed.
    public void Answer(Node node, string? button, string? text)
    {
        if (Plugin is not { Length: > 0 } plugin || node.Xenon is not { } xenon)
        {
            return;
        }
        _ = xenon.CallAsync("plugin.answer", new { plugin, notice = Id, button, text });
    }
}
