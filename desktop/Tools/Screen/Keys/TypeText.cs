using System.Text.Json;

namespace Xenon;

// type types into the focused text field; clear replaces what it holds.
sealed class TypeText(Elements elements)
{
    public async Task<object> Run(JsonElement args, CancellationToken stop)
    {
        var text = args.GetProperty("text").GetString()!;
        var clear = args.TryGetProperty("clear", out var replace) && replace.GetBoolean();
        var held = await Act(text, clear, stop);
        var check = held == null ? null : $"the field holds “{Tail(held)}”";
        return await elements.Look($"Typed “{text}”", check);
    }

    // Act types without looking, for do's steps; it returns what the field holds.
    public static async Task<string?> Act(string text, bool clear, CancellationToken stop)
    {
        await Desktop.Acting();
        await Cursor.Type();
        return await Desktop.Type(text, clear, stop);
    }

    // Tail is the end of a long text, as a document's, where the typing went.
    static string Tail(string text) => text.Length <= tailLength ? text : "…" + text[^tailLength..];

    const int tailLength = 200;
}
