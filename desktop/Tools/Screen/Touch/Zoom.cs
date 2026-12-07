using System.Text.Json;

namespace Xenon;

// zoom zooms at a place in the window in front, given as 0 to 1000 across and down it.
sealed class Zoom(Elements elements)
{
    public async Task<object> Run(JsonElement args, CancellationToken stop)
    {
        var x = args.GetProperty("x").GetInt32();
        var y = args.GetProperty("y").GetInt32();
        var direction = args.GetProperty("direction").GetString()!;
        var window = await Desktop.Acting();
        var at = window.At(x, y);
        await Cursor.Pinch(at, spread: direction == "in");
        stop.ThrowIfCancellationRequested();
        await Input.Zoom(at, direction);
        return await elements.Look($"Zoomed {direction} at {x}, {y}");
    }
}
