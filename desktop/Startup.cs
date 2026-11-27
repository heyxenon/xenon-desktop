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
        File.WriteAllText(Path.Combine(autostart, "xenon.desktop"), $"[Desktop Entry]\nType=Application\nName=xenon\nIcon=xenon\nExec={command}\n");
        InstallIcon();
#endif
    }

#if !WINDOWS
    // InstallIcon puts xenon's icon where desktop files find it by name.
    static void InstallIcon()
    {
        var apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "icons", "hicolor", "256x256", "apps");
        Directory.CreateDirectory(apps);
        using var icon = typeof(Startup).Assembly.GetManifestResourceStream("app-icon-256.png")!;
        using var file = File.Create(Path.Combine(apps, "xenon.png"));
        icon.CopyTo(file);
    }
#endif
}
