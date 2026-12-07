using System.Text.Json;

namespace Xenon;

// screen lists the window in front and its elements, with a picture of the
// same area that tap_at, drag and zoom take their places across.
sealed class ReadScreen(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        Elements.View screen;
        try
        {
            screen = await elements.Read();
        }
        // With no window in front (InvalidOperationException) there is no picture either.
        catch (Exception e) when (e is not InvalidOperationException)
        {
            // The picture alone still shows the app, and tap_at acts on it.
            using var shot = await Desktop.Capture();
            return new { picture = Picture.Of(shot), failure = $"The window's elements couldn't be read: {e.Message}" };
        }
        using var capture = await Desktop.Capture();
        return new { screen.InFront, screen.Elements, picture = Picture.Of(capture) };
    }
}
