using System.Text.Json;

namespace Xenon;

// scroll turns the wheel over the middle of the window in front.
sealed class Scroll(Elements elements)
{
    public async Task<object> Run(JsonElement args, CancellationToken stop)
    {
        var direction = args.GetProperty("direction").GetString()!;
        await Act(direction, stop);
        return await elements.Look($"Scrolled {direction}");
    }

    // Act scrolls without looking, for do's steps.
    public static async Task Act(string direction, CancellationToken stop)
    {
        var window = await Desktop.Acting();
        await Cursor.Scroll(window.Centre, direction);
        stop.ThrowIfCancellationRequested();
        await Input.Scroll(window.Centre, direction);
    }
}
