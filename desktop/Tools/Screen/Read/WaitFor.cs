using System.Text.Json;

namespace Xenon;

// wait_for returns the screen once the text is on it.
sealed class WaitFor(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        var text = args.GetProperty("text").GetString()!;
        return await elements.WaitFor(text);
    }
}
