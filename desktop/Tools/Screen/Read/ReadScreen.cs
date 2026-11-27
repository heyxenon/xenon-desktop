using System.Text.Json;

namespace Xenon;

// screen lists the window in front and its elements, with a picture of the
// same area that tap_at, drag and zoom take their places across.
sealed class ReadScreen(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        var screen = await elements.Read();
        using var capture = await Desktop.Capture();
        return new { screen.InFront, screen.Elements, picture = Picture.Of(capture) };
    }
}
