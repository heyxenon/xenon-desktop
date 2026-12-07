namespace Xenon;

static partial class Startup
{
    // DoNotVerify, since without it a missing config folder gives "" and a
    // path relative to wherever xenon started.
    static readonly string entry = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "autostart", "xenon.desktop");

    public static bool Enabled => File.Exists(entry);

    public static void Enable()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(entry)!);
        File.WriteAllText(entry, $"[Desktop Entry]\nType=Application\nName=xenon\nIcon=xenon\nExec=\"{Program()}\" {Background}\n");
        InstallIcon();
    }

    public static void Disable() => File.Delete(entry);

    // An AppImage runs from a folder that is gone once it quits.
    static string Program() => Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } appImage ? appImage : Environment.ProcessPath!;

    // InstallIcon puts xenon's icon where desktop files find it by name.
    static void InstallIcon()
    {
        var apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "icons", "hicolor", "256x256", "apps");
        Directory.CreateDirectory(apps);
        using var icon = typeof(Startup).Assembly.GetManifestResourceStream("app-icon-256.png")!;
        using var file = File.Create(Path.Combine(apps, "xenon.png"));
        icon.CopyTo(file);
    }
}
