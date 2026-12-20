using System.ComponentModel;
using System.Diagnostics;

namespace Xenon;

// Browser opens pages in the default browser.
static class Browser
{
    public static void Open(Uri page)
    {
        try
        {
            Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception)
        {
            // No browser is set.
        }
    }
}
