namespace Xenon;

// Signal sets off this computer's plugins from the command line, as
// `Xenon.Desktop signal <name> [text]`, for scripts and the desktop's own shortcuts.
static class Signal
{
    // Go waits this long to start before a signal gives up.
    static readonly TimeSpan startWait = TimeSpan.FromSeconds(30);

    // Of is the signal these arguments ask for, or null when they ask for none.
    public static object? Of(string[] args) => args is ["signal", var name, .. var text]
        ? new { name, text = text.Length > 0 ? string.Join(' ', text) : null, from = "command_line" }
        : null;

    // Send hands the signal to Go, once Go runs, and answers why it failed, if it did.
    public static async Task<string?> Send(Node node, object signal)
    {
        var xenon = node.Xenon;
        if (xenon == null)
        {
            var started = new TaskCompletionSource();
            node.Started += started.SetResult;
            try
            {
                await started.Task.WaitAsync(startWait);
            }
            catch (TimeoutException)
            {
                return "xenon didn't start within 30 seconds.";
            }
            finally
            {
                node.Started -= started.SetResult;
            }
            xenon = node.Xenon!;
        }
        return await xenon.CallAsync("plugin.signal", signal);
    }
}
