namespace Xenon;

static partial class ListApps
{
    // Installed lists what GIO says the app menu shows: it reads the XDG data
    // folders, lets the user's desktop files hide the system's, and applies
    // NoDisplay, Hidden, OnlyShowIn and NotShowIn for this desktop.
    public static partial List<App> Installed()
    {
        Gio.Module.Initialize();
        var all = Gio.AppInfoHelper.GetAll();
        var count = GLib.List.Length(all);
        var apps = new List<App>();
        for (uint i = 0; i < count; i++)
        {
            // GirCore hands over GIO's list as raw pointers, each an app info xenon now owns.
            var pointer = GLib.List.NthData(all, i);
            var app = (Gio.AppInfo)GObject.Internal.InstanceWrapper.WrapHandle<Gio.AppInfoHelper>(pointer, true);
            // An app info without an ID didn't come from a desktop file, so open_app couldn't start it.
            var id = app.GetId();
            if (app.ShouldShow() && id != null)
            {
                apps.Add(new App(app.GetDisplayName(), Package(id), () => Launch(app)));
            }
        }
        // GIO hands over the list and the app infos in it. Xenon keeps the app
        // infos, so it frees only the list, then marks GirCore's handle invalid
        // so GirCore doesn't free the list a second time.
        GLib.List.Free(all);
        all.Handle.SetHandleAsInvalid();
        return apps;
    }

    // Launch starts the app through GIO, which runs its desktop file's command
    // or asks it over D-Bus, as the app menu does.
    static void Launch(Gio.AppInfo app)
    {
        if (!app.Launch(null, null))
        {
            throw new InvalidOperationException($"{app.GetDisplayName()} didn't start.");
        }
    }

    // Package is GIO's app ID without its .desktop ending, as open_app takes it.
    static string Package(string id)
    {
        if (id.EndsWith(".desktop", StringComparison.Ordinal))
        {
            return id[..^".desktop".Length];
        }
        return id;
    }
}
