using System.Text.Json;

namespace Xenon;

// Name is the model's ID, as Go's "model" setting expects. Key is only a
// key the person just typed: Go keeps it, and finds it again itself.
// ThinkOn names another device that answers for this one, which then
// needs no model of its own. It matches Go's "Who". The choice is saved to
// model.json so xenon starts with it.
record Choice(string? Provider, string? Name, string? Key = null, string? ThinkOn = null)
{
    // Picked mirrors model.json.
    record Picked(string? Provider, string? Model, string? ThinkOn = null);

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
