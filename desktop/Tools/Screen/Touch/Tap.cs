using System.Text.Json;

namespace Xenon;

// tap presses an element, given by its ref or its label, with its own action
// where it has one, else clicks its centre.
sealed class Tap(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        var target = args.GetProperty("ref").GetString()!;
        await Press(elements.Find(target));
        return await elements.Settled();
    }

    // Press presses an element, picked by its ref or its label.
    public static async Task Press(Elements.Element element)
    {
        // An element can go after the screen was read, and its window can leave
        // the front, as when a prompt comes up over it; pressing either would
        // hit something else.
        if (element.Window != await Desktop.FrontWindowId() || !await element.IsShowing())
        {
            throw new InvalidOperationException($"{element.Ref} is gone. Read the screen again.");
        }
        if (element.Centre != null)
        {
            await Cursor.Tap(element.Centre.Value);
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
