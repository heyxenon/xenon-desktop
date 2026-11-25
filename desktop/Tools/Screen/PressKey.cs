using System.Text.Json;

namespace Xenon;

// press_key presses a key or a chord, such as enter, f5 or ctrl+s, in the window in front.
sealed class PressKey(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        await Input.PressKeys(args.GetProperty("key").GetString()!);
        return await elements.Settled();
    }
}
