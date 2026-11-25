using SkiaSharp;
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

    const string screenshotRefused = "Xenon can't see the screen until you allow screenshots when the desktop asks.";

    // Screenshot takes a picture of the whole screen through the Screenshot
    // portal, without asking the person to pick an area.
    public static async Task<SKBitmap> Screenshot()
    {
        using var bus = new DBusConnection(DBusAddress.Session!);
        await bus.ConnectAsync();
        var screenshot = new DBusService(bus, Name).CreateScreenshot(Path);
        var results = await Request(bus, screenshotRefused, token => screenshot.ScreenshotAsync("", new()
        {
            ["handle_token"] = token,
            ["interactive"] = false,
        }));
        // The portal saves the picture as a PNG file and gives its address; xenon reads it and removes it.
        var file = new Uri(results["uri"].GetString()).LocalPath;
        try
        {
            return SKBitmap.Decode(file) ?? throw new InvalidOperationException("The desktop's screenshot couldn't be read.");
        }
        finally
        {
            File.Delete(file);
        }
    }

    // Request makes one request and waits for its answer, which comes as a
    // Response signal from a request object. That object's path is made from
    // xenon's bus name and the token, so xenon watches it before asking. When
    // the person says no, it throws with refused, which tells them what to do.
    public static async Task<Dictionary<string, VariantValue>> Request(DBusConnection bus, string refused, Func<string, Task<ObjectPath>> ask)
    {
        var token = $"xenon{Interlocked.Increment(ref requests)}";
        var sender = bus.UniqueName!.TrimStart(':').Replace('.', '_');
        var request = new DBusService(bus, Name).CreateRequest($"{Path}/request/{sender}/{token}");
        var answer = new TaskCompletionSource<(uint Response, Dictionary<string, VariantValue> Results)>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watching = await request.WatchResponseAsync(response => answer.TrySetResult(response), emitOnCapturedContext: false);
        await ask(token);
        var (code, results) = await answer.Task.WaitAsync(answerLimit);
        // 0 is success; 1 is the person saying no, and 2 is any other end.
        if (code != 0)
        {
            throw new UnauthorizedAccessException(refused);
        }
        return results;
    }
}
