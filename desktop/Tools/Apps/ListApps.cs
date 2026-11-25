using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Xenon;

// The apps the Start menu or the Linux app menu lists. The package is the
// shell's app ID on Windows and GIO's app ID on Linux.
static class ListApps
{
    // Start launches the app as the menu would.
    public record App(string Name, string Package, [property: JsonIgnore] Action Start);

    public static Task<object> Run(JsonElement args)
    {
        var sorted = Installed()
            .DistinctBy(app => app.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(app => app.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return Task.FromResult<object>(new { apps = sorted });
    }

#if WINDOWS
    // Installed lists the shell's Apps folder, which is what the Start menu shows.
    public static List<App> Installed()
    {
        var apps = new List<App>();
        var shellType = Type.GetTypeFromProgID("Shell.Application")!;
        dynamic shell = Activator.CreateInstance(shellType)!;
        foreach (var item in shell.NameSpace("shell:AppsFolder").Items())
        {
            // The shell's items are dynamic; plain strings keep the launch simple.
            string name = item.Name;
            string id = item.Path;
            apps.Add(new App(name, id, () => Launch(id)));
        }
        return apps;
    }

    // Launch opens the app through the shell, as the Start menu does.
    static void Launch(string id)
    {
        Process.Start("explorer.exe", $@"shell:AppsFolder\{id}")?.Dispose();
    }
#else
    // Installed lists what GIO says the app menu shows: it reads the XDG data
    // folders, lets the user's desktop files hide the system's, and applies
    // NoDisplay, Hidden, OnlyShowIn and NotShowIn for this desktop.
    public static List<App> Installed()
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
        if (id.EndsWith(".desktop"))
        {
            return id[..^".desktop".Length];
        }
        return id;
    }
#endif
}
