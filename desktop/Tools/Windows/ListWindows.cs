using System.Text.Json;

namespace Xenon;

// list_windows lists the open windows: title, app, minimized, and why xenon can't operate one.
static class ListWindows
{
    public static async Task<object> Run(JsonElement args) => new { windows = await Desktop.Windows() };
}
