namespace Xenon;

partial class CursorWindow
{
    // Wayland lets no app lay a window over other apps' windows.
    public static bool OverlaysAllowed => !Portal.OnWayland;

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

    // Without a compositor nothing see-through can show, so an X window cut to the cursor's shape stands in.
    ShapedCursorWindow? shaped;

    public bool CanDraw => SeeThrough || X11.CanShape();

    void MakeClickThrough() => X11.MakeOverlay(XWindow());

    // The window manager stacks the windows it raises above one it doesn't manage, so each action raises it again.
    public void Present()
    {
        if (!SeeThrough)
        {
            shaped ??= new ShapedCursorWindow();
            shaped.Show();
            return;
        }
        if (!IsVisible)
        {
            Show();
        }
        X11.Raise(XWindow());
    }

    void Redraw()
    {
        if (SeeThrough)
        {
            View.InvalidateVisual();
            return;
        }
        shaped?.Draw(View, covered, scaling);
    }

    public void Vanish()
    {
        Hide();
        shaped?.Hide();
    }

    nuint XWindow() => (nuint)TryGetPlatformHandle()!.Handle;
}
