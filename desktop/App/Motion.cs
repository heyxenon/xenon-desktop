#if WINDOWS
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;
#else
using System.Diagnostics;
#endif

namespace Xenon;

// Motion says whether the person asked their desktop for less motion, so the
// app skips its animations.
static class Motion
{
    public static readonly bool Reduced = ReadReduced();

#if WINDOWS
    static unsafe bool ReadReduced()
    {
        int animates = 1;
        PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCLIENTAREAANIMATION, 0, &animates, 0);
        return animates == 0;
    }
#else
    // GNOME's switch; other desktops have no common one, so they animate.
    static bool ReadReduced()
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
#endif
}
