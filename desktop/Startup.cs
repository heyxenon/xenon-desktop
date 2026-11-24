#if WINDOWS
using Microsoft.Win32;
#endif

namespace Xenon;

// Startup starts xenon in the background when the person signs in.
static class Startup
{
    public const string Background = "--background";

    public static void Enable()
    {
        var command = $"\"{Environment.ProcessPath}\" {Background}";
#if WINDOWS
        using var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        run.SetValue("xenon", command);
#else
        var autostart = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart");
        Directory.CreateDirectory(autostart);
        File.WriteAllText(Path.Combine(autostart, "xenon.desktop"), $"[Desktop Entry]\nType=Application\nName=xenon\nExec={command}\n");
#endif
    }
}
