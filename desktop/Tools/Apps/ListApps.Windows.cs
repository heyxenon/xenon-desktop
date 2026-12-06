using System.Diagnostics;

namespace Xenon;

static partial class ListApps
{
    // Installed lists the shell's Apps folder, which is what the Start menu shows.
    public static partial List<App> Installed()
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
}
