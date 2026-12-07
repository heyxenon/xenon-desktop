using System.Text.Json;

namespace Xenon;

// open_app opens an app from list_apps, by its package or its name, and
// returns the screen once its window is in front.
sealed class OpenApp(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        var (name, screen) = await Act(args.GetProperty("app").GetString()!);
        return await elements.Look($"Opened {name}", read: () => Task.FromResult(screen));
    }

    // Act opens the app and waits for its window without a picture, for do's steps.
    public async Task<(string Name, Elements.View Screen)> Act(string name)
    {
        var app = Find(name);
        var before = await Desktop.FrontWindowId();
        app.Start();
        return (app.Name, await elements.Opened(before));
    }

    // Find takes a package, or an app's name: a whole name first, then part of one.
    static ListApps.App Find(string name)
    {
        var apps = ListApps.Installed();
        var byPackage = apps.FirstOrDefault(app => app.Package.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (byPackage != null)
        {
            return byPackage;
        }
        var byName = apps.FirstOrDefault(app => app.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (byName != null)
        {
            return byName;
        }
        var byPart = apps.FirstOrDefault(app => app.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
        if (byPart != null)
        {
            return byPart;
        }
        throw new ArgumentException($"There is no app named {name}.");
    }
}
