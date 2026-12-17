using System.Text.Json;
using System.Text.Json.Serialization;

namespace Xenon;

// The apps the Start menu or the Linux app menu lists. The package is the
// shell's app ID on Windows and GIO's app ID on Linux.
static partial class ListApps
{
    // Start launches the app as the menu would.
    public sealed record App(string Name, string Package, [property: JsonIgnore] Action Start);

    public static Task<object> Run(JsonElement args)
    {
        var sorted = Installed()
            .DistinctBy(app => app.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(app => app.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return Task.FromResult<object>(new { apps = sorted });
    }

    public static partial List<App> Installed();
}
