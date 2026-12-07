using System.Diagnostics;

namespace Xenon;

static partial class Motion
{
    // GNOME's switch; other desktops have no common one, so they animate.
    private static partial bool ReadReduced()
    {
        try
        {
            using var gsettings = Process.Start(new ProcessStartInfo("gsettings", "get org.gnome.desktop.interface enable-animations")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            var answer = gsettings.StandardOutput.ReadToEnd().Trim();
            gsettings.WaitForExit();
            return answer == "false";
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false; // no gsettings
        }
    }
}
