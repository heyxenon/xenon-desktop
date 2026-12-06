using Microsoft.Win32;

namespace Xenon;

static partial class Startup
{
    const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool Enabled
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(runKey);
            return run?.GetValue("xenon") != null;
        }
    }

    public static void Enable()
    {
        using var run = Registry.CurrentUser.CreateSubKey(runKey);
        run.SetValue("xenon", $"\"{Environment.ProcessPath}\" {Background}");
    }

    public static void Disable()
    {
        using var run = Registry.CurrentUser.OpenSubKey(runKey, writable: true);
        run?.DeleteValue("xenon", throwOnMissingValue: false);
    }
}
