using System.Text.Json;

namespace Xenon;

// tap presses an element with its own action where it has one, else clicks its centre.
sealed class Tap(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        var reference = args.GetProperty("ref").GetString()!;
        await Press(reference, elements.Find(reference));
        return await elements.Settled();
    }

    // Press presses an element. Name is the ref or label it was picked by,
    // which the error uses if the element has gone.
    public static async Task Press(string name, Elements.Element element)
    {
        // An element can go after the screen was read; pressing its old place would hit something else.
        if (!await element.IsShowing())
        {
            throw new InvalidOperationException($"{name} is gone. Read the screen again.");
        }
        if (element.Action != null)
        {
            await element.Action();
        }
        else if (element.Centre != null)
        {
            await Input.Click(element.Centre.Value);
        }
        else
        {
            throw new InvalidOperationException($"“{element.Label}” has no action and no place on screen to click.");
        }
    }
}
