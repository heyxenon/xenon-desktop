using System.ComponentModel;
using System.Diagnostics;

namespace Xenon;

// Browser opens pages in the default browser. Started with no startup id, a
// browser on GNOME's Wayland opens behind xenon, as nothing shows the person
// asked for it; xdg-open hands the id on to the browser as its activation token.
static class Browser
{
    public static void Open(Uri page)
    {
        var open = new ProcessStartInfo("xdg-open") { ArgumentList = { page.AbsoluteUri } };
        try
        {
            var id = X11.StartupId();
            open.Environment["DESKTOP_STARTUP_ID"] = id;
            open.Environment["XDG_ACTIVATION_TOKEN"] = id;
        }
        catch (InvalidOperationException)
        {
            // With no X server the page still opens, perhaps behind xenon.
        }
        try
        {
            Process.Start(open)?.Dispose();
        }
        catch (Win32Exception)
        {
            // No xdg-open: there is no browser to open.
        }
    }
}
