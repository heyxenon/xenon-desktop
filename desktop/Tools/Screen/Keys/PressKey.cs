using System.Text.Json;

namespace Xenon;

// press_key presses a key or a chord, such as enter, f5 or ctrl+s, in the window in front.
sealed class PressKey(Elements elements)
{
    public async Task<object> Run(JsonElement args, CancellationToken stop)
    {
        var key = args.GetProperty("key").GetString()!;
        await Act(key, stop);
        return await elements.Look($"Pressed {key}");
    }

    // Act presses without looking, for do's steps.
    public static async Task Act(string key, CancellationToken stop)
    {
        await Desktop.Acting();
        await Cursor.Key(key);
        stop.ThrowIfCancellationRequested();
        await Input.PressKeys(key);
    }
}
