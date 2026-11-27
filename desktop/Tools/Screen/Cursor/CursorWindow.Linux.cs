namespace Xenon;

partial class CursorWindow
{
    // Wayland lets no app lay a window over other apps' windows.
    public static bool Allowed => !Portal.OnWayland;

    // ReduceMotion reads GNOME's animations switch, which other desktops share.
    public static bool ReduceMotion()
    {
        const string schemaId = "org.gnome.desktop.interface";
        const string key = "enable-animations";
        Gio.Module.Initialize();
        var schema = Gio.SettingsSchemaSource.GetDefault()?.Lookup(schemaId, recursive: true);
        if (schema == null || !schema.HasKey(key))
        {
            return false;
        }
        return !Gio.Settings.New(schemaId).GetBoolean(key);
    }

    void MakeClickThrough() => X11.MakeOverlay(XWindow());

    // The window manager stacks the windows it raises above one it doesn't manage.
    void Raise() => X11.Raise(XWindow());

    nuint XWindow() => (nuint)TryGetPlatformHandle()!.Handle;
}
