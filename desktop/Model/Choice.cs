using System.Text.Json;

namespace Xenon;

// Name is the model's ID, as Go's "model" setting expects. Key is only a
// key the person just typed: Go keeps it, and finds it again itself.
// ThinkOn names another device that answers for this one, which then
// needs no model of its own. It matches Go's "Who". The choice is saved to
// model.json so xenon starts with it.
record Choice(string? Provider, string? Name, string? Key = null, string? ThinkOn = null)
{
    // Picked mirrors model.json. Name, ProviderName and Email are kept to
    // show who answers: the model's and provider's names, and the account
    // signed in, if it is one. ThinkOn is the device that answers instead,
    // when there is one.
    record Picked(string? Provider, string? Model, string? Name = null, string? ThinkOn = null, string? ProviderName = null, string? Email = null);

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

    // SavedName is the saved model's name as people see it, or null with none.
    public static string? SavedName()
    {
        if (!File.Exists(file))
        {
            return null;
        }
        var saved = JsonSerializer.Deserialize<Picked>(File.ReadAllText(file), GoJson.Options)!;
        var provider = saved.ProviderName ?? saved.Provider ?? "";
        if (saved.ThinkOn != null)
        {
            return Words.Start.UseAiOn(saved.Name ?? saved.ThinkOn);
        }
        return saved.Email != null ? Words.Model.SavedAccount(provider, saved.Email) : Words.Model.Saved(provider, saved.Name ?? saved.Model ?? "");
    }

    // Save keeps the choice Go took, with the names people see for it.
    public static void Save(Choice choice, string name, string? providerName = null, string? email = null)
    {
        Directory.CreateDirectory(Node.Home);
        File.WriteAllText(file, JsonSerializer.Serialize(new Picked(choice.Provider, choice.Name, name, choice.ThinkOn, providerName, email), GoJson.Options));
    }
}
