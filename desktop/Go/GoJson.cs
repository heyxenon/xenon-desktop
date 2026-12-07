using System.Text.Json;

namespace Xenon;

// Go's JSON uses camelCase names.
static class GoJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    // A call's error comes back already in the person's language.
    public static T Call<T>(this Bind bind, string name, object args)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(bind.Call(name, JsonSerializer.Serialize(args, Options)), Options)!;
        }
        catch (InvalidOperationException failure)
        {
            throw new InvalidOperationException(Say(failure.Message), failure);
        }
    }

    // CallAsync runs a call off the calling thread; whatever fails comes back as the one InvalidOperationException.
    public static async Task<T> CallAsync<T>(this Bind bind, string name, object args)
    {
        try
        {
            return await Task.Run(() => bind.Call<T>(name, args));
        }
        catch (Exception failure) when (failure is not InvalidOperationException)
        {
            throw new InvalidOperationException(failure.Message, failure);
        }
    }

    // CallAsync runs a call off the calling thread, and answers null, or why Go refused.
    public static async Task<string?> CallAsync(this Bind bind, string name, object args)
    {
        try
        {
            await Task.Run(() => bind.Call(name, JsonSerializer.Serialize(args, Options)));
            return null;
        }
        catch (Exception failure)
        {
            return failure.Message;
        }
    }

    // Say turns what Go tells the person into words: a word as JSON,
    // {"word","args"}, said through Words.Format, or else plain text from
    // outside xenon, such as a model service's own message, as it is.
    public static string Say(string text)
    {
        if (!text.StartsWith('{'))
        {
            return text;
        }
        try
        {
            using var word = JsonDocument.Parse(text);
            return Say(word.RootElement);
        }
        catch (JsonException)
        {
            return text;
        }
    }

    // Word is a word as Go hands it on, e.g. {"word":"bluetooth.off"}, for a
    // device that may show it in another language.
    public static string Word(string key, object? args = null) => JsonSerializer.Serialize(new { word = key, args }, Options);

    public static string Say(JsonElement word)
    {
        if (word.ValueKind != JsonValueKind.Object || !word.TryGetProperty("word", out var key))
        {
            return word.ToString();
        }
        var holes = new Dictionary<string, object?>();
        if (word.TryGetProperty("args", out var args) && args.ValueKind == JsonValueKind.Object)
        {
            foreach (var arg in args.EnumerateObject())
            {
                holes[arg.Name] = Hole(arg.Value);
            }
        }
        return Words.Format(key.GetString() ?? "", holes);
    }

    // Counts stay numbers, so plurals pick the right form. A hole may hold
    // another word, such as why a key couldn't be saved.
    static object? Hole(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt64(out var whole) => whole,
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.String => Say(value.GetString()!),
        _ => value.ToString(),
    };
}
