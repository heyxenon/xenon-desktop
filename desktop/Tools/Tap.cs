using System.Text.Json;

namespace Xenon;

// tap presses an element with its own action where it has one, else clicks its centre.
sealed class Tap(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        var element = elements.Find(args.GetProperty("ref").GetString()!);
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
