using System.Text.Json;

namespace Xenon;

// Signal sets off this computer's plugins from the command line, as
// `Xenon.Desktop signal <name> [text]`, for scripts and the desktop's own shortcuts.
static class Signal
{
    // From is a word as JSON, which Go says as "the command line".
    static readonly string from = JsonSerializer.Serialize(new { word = "plugins.command_line" });

    // Of is the signal these arguments ask for, or null when they ask for none.
    public static object? Of(string[] args) => args is ["signal", var name, .. var text]
        ? new { name, text = text.Length > 0 ? string.Join(' ', text) : null, from }
        : null;

    // Send hands the signal to Go, once Go runs.
    public static void Send(Node node, object signal)
    {
        if (node.Xenon is { } xenon)
        {
            _ = xenon.CallAsync("plugin.signal", signal);
            return;
        }
        void Started()
        {
            node.Started -= Started;
            Send(node, signal);
        }
        node.Started += Started;
    }
}
