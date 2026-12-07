using System.Text.Json;

namespace Xenon;

// drag drags from one place in the window in front to another, given as 0 to 1000 across and down it.
sealed class Drag(Elements elements)
{
    public async Task<object> Run(JsonElement args, CancellationToken stop)
    {
        var fromX = args.GetProperty("from_x").GetInt32();
        var fromY = args.GetProperty("from_y").GetInt32();
        var toX = args.GetProperty("to_x").GetInt32();
        var toY = args.GetProperty("to_y").GetInt32();
        // A drag that doesn't move would only click.
        if (fromX == toX && fromY == toY)
        {
            throw new ArgumentException("A drag needs two different points.");
        }
        var window = await Desktop.Acting();
        var from = window.At(fromX, fromY);
        var to = window.At(toX, toY);
        var duration = Input.DragDuration;
        if (args.TryGetProperty("seconds", out var seconds))
        {
            duration = TimeSpan.FromSeconds(seconds.GetDouble());
        }
        await Cursor.Drag(from, to, duration);
        await Input.Drag(from, to, duration, stop);
        return await elements.Look($"Dragged from {fromX}, {fromY} to {toX}, {toY}");
    }
}
