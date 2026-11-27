using System.Text.Json;

namespace Xenon;

// scroll turns the wheel over the middle of the window in front.
sealed class Scroll(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        var direction = args.GetProperty("direction").GetString()!;
        var window = await Desktop.Box();
        await Cursor.Scroll(window.Centre, direction);
        await Input.Scroll(window.Centre, direction);
        return await elements.Settled();
    }
}
