using System.Text.Json;

namespace Xenon;

// focus_window brings an open window to the front, so the other tools act on it.
sealed class FocusWindow(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        var name = args.GetProperty("window").GetString()!;
        var window = await Find(name);
        if (window.Inoperable != null)
        {
            throw new InvalidOperationException(window.Inoperable);
        }
        await window.Raise();
        return await elements.Read();
    }

    // Find takes a window's whole title, part of one, or its app's name, in that order.
    static async Task<OpenWindow> Find(string name)
    {
        var windows = await Desktop.Windows();
        var byTitle = windows.FirstOrDefault(window => window.Title.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (byTitle != null)
        {
            return byTitle;
        }
        var byPartOfTitle = windows.FirstOrDefault(window => window.Title.Contains(name, StringComparison.OrdinalIgnoreCase));
        if (byPartOfTitle != null)
        {
            return byPartOfTitle;
        }
        var byApp = windows.FirstOrDefault(window => window.App.Contains(name, StringComparison.OrdinalIgnoreCase));
        if (byApp != null)
        {
            return byApp;
        }
        throw new ArgumentException($"No open window called {name}. See list_windows.");
    }
}
