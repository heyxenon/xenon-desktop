using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// Portal makes requests of xdg-desktop-portal, the desktop's service for what
// an app may do only with the person's leave, such as driving the mouse.
static class Portal
{
    // Wayland sessions say so. Under X11, xenon drives and sees the screen itself.
    public static bool OnWayland => Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") == "wayland";

    public const string Name = "org.freedesktop.portal.Desktop";
    public const string Path = "/org/freedesktop/portal/desktop";

    // The person may have to walk over to answer the desktop's dialog, so
    // xenon waits this long for an answer.
    static readonly TimeSpan answerLimit = TimeSpan.FromMinutes(10);

    static int requests;

    // Request makes one request and waits for its answer, which comes as a
    // Response signal from a request object. That object's path is made from
    // xenon's bus name and the token, so xenon watches it before asking. When
    // the person says no, or the request ends any other way, it throws with
    // refused, which tells them what to do.
    // Cancelled or out of time, it closes the request, and so the desktop's dialog.
    public static async Task<Dictionary<string, VariantValue>> Request(DBusConnection bus, string refused, Func<string, Task<ObjectPath>> ask, CancellationToken cancel = default)
    {
        var token = $"xenon{Interlocked.Increment(ref requests)}";
        var sender = bus.UniqueName!.TrimStart(':').Replace('.', '_');
        var request = new DBusService(bus, Name).CreateRequest($"{Path}/request/{sender}/{token}");
        var answer = new TaskCompletionSource<(uint Response, Dictionary<string, VariantValue> Results)>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watching = await request.WatchResponseAsync(response => answer.TrySetResult(response), emitOnCapturedContext: false);
        await ask(token);
        uint code;
        Dictionary<string, VariantValue> results;
        try
        {
            (code, results) = await answer.Task.WaitAsync(answerLimit, cancel);
        }
        catch (Exception gaveUp) when (gaveUp is OperationCanceledException or TimeoutException)
        {
            await request.CloseAsync();
            throw;
        }
        // 0 is success; 1 is the person saying no, and 2 is any other end.
        if (code != 0)
        {
            throw new UnauthorizedAccessException(refused);
        }
        return results;
    }
}
