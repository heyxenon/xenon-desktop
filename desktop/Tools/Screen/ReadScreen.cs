using System.Text.Json;

namespace Xenon;

// screen lists the window in front and its elements. It sends no picture:
// an app tool's result is JSON, which carries no image.
sealed class ReadScreen(Elements elements)
{
    public async Task<object> Run(JsonElement args) => await elements.Read();
}
