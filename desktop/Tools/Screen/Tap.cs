using System.Text.Json;

namespace Xenon;

// tap presses an element with its own action where it has one, else clicks its centre.
sealed class Tap(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        var reference = args.GetProperty("ref").GetString()!;
        var element = elements.Find(reference);
        // An element can go after the screen was read; pressing its old place would hit something else.
        if (!await element.IsShowing())
        {
            throw new InvalidOperationException($"{reference} is gone. Read the screen again.");
        }
        if (element.Action != null)
        {
            await element.Action();
        }
        else if (element.Centre != null)
        {
            Input.Click(element.Centre.Value);
        }
        else
        {
            throw new InvalidOperationException($"“{element.Label}” has no action and no place on screen to click.");
        }
        return await elements.Settled();
    }
}
