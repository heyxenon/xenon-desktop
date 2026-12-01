using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace Xenon;

// DoNotDisturb is GNOME's: with banners off, notices wait in its list
// unshown. Other desktops share no switch for it.
static class DoNotDisturb
{
    const string missing = "Do Not Disturb works only on GNOME on this computer.";

    // gsettings answers at once, unless dconf hangs.
    static readonly TimeSpan limit = TimeSpan.FromSeconds(5);

    public static async Task<object> Run(JsonElement args)
    {
        var on = args.GetProperty("on").GetBoolean();
        var set = new ProcessStartInfo("gsettings", ["set", "org.gnome.desktop.notifications", "show-banners", on ? "false" : "true"])
        {
            RedirectStandardError = true,
        };
        try
        {
            using var gsettings = Process.Start(set)!;
            using var timeout = new CancellationTokenSource(limit);
            try
            {
                await gsettings.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                gsettings.Kill();
                throw new TimeoutException("Do Not Disturb didn't change within 5 seconds.");
            }
            if (gsettings.ExitCode != 0)
            {
                throw new InvalidOperationException(missing);
            }
        }
        catch (Win32Exception)
        {
            throw new InvalidOperationException(missing); // no gsettings
        }
        return new { };
    }
}
