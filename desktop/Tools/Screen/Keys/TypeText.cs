using System.Text.Json;

namespace Xenon;

// type types into the focused text field; clear replaces what it holds.
sealed class TypeText(Elements elements)
{
    public async Task<object> Run(JsonElement args)
    {
        var text = args.GetProperty("text").GetString()!;
        var clear = args.TryGetProperty("clear", out var replace) && replace.GetBoolean();
        await Cursor.Type();
        await Desktop.Type(text, clear);
        return await elements.Settled();
    }
}
