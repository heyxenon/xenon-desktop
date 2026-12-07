using System.Text.Json;

namespace Xenon;

// tap_at clicks a place in the window in front, given as 0 to 1000 across and down it.
sealed class TapAt(Elements elements)
{
    public async Task<object> Run(JsonElement args, CancellationToken stop)
    {
        var x = args.GetProperty("x").GetInt32();
        var y = args.GetProperty("y").GetInt32();
        var window = await Desktop.Acting();
        var at = window.At(x, y);
        var hold = TimeSpan.Zero;
        if (args.TryGetProperty("seconds", out var seconds))
        {
            hold = TimeSpan.FromSeconds(seconds.GetDouble());
        }
        var right = args.TryGetProperty("right", out var button) && button.GetBoolean();
        await Cursor.Tap(at, hold);
        await Input.Click(at, hold, right, stop);
        var holding = hold > TimeSpan.Zero ? $" for {hold.TotalSeconds} s" : "";
        var clicked = right ? "Right-clicked" : "Clicked";
        return await elements.Look($"{clicked} {x}, {y}{holding}");
    }
}
