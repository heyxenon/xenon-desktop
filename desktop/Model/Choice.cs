using System.Text.Json;

namespace Xenon;

// Saved to model.json so xenon starts with it; Key is only one just typed, as Go keeps keys.
sealed record Choice(string? Provider, string? Name, string? Key = null, string? ThinkOn = null)
{
    // Picked mirrors model.json.
    sealed record Picked(string? Provider, string? Model, string? ThinkOn = null);

    static readonly string file = Path.Combine(Node.Home, "model.json");

    public static Choice? Saved()
    {
        if (!File.Exists(file))
        {
            return null;
        }
        var saved = JsonSerializer.Deserialize<Picked>(File.ReadAllText(file), GoJson.Options)!;
        return new Choice(saved.Provider, saved.Model, ThinkOn: saved.ThinkOn);
    }

    // Save keeps the choice Go took, without a key, which Go keeps itself.
    public static void Save(Choice choice)
    {
        Directory.CreateDirectory(Node.Home);
        File.WriteAllText(file, JsonSerializer.Serialize(new Picked(choice.Provider, choice.Name, choice.ThinkOn), GoJson.Options));
    }
}
