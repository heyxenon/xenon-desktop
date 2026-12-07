using System.Text.Json;

namespace Xenon;

// focus_window brings an open window to the front, so the other tools act on it.
sealed class FocusWindow(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        var title = await Act(args.GetProperty("window").GetString()!);
        return await elements.Look($"Brought “{title}” to the front", read: elements.Read);
    }

    // Act raises the window without a picture, for do's steps, and returns its title.
    public static async Task<string> Act(string name)
    {
        var window = await Find(name);
        if (window.Inoperable != null)
        {
            throw new InvalidOperationException(window.Inoperable);
        }
        await window.Raise();
        return window.Title;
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
