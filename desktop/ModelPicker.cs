using System.Text.Json;
using Avalonia.Controls;
using GitCredentialManager;

namespace Xenon;

// ModelPicker lists the models from Call("models"). The pick is saved to
// model.json and the API key to the system credential store.
static class ModelPicker
{
    public record Model(string Id, string Name);
    public record Provider(string Id, string Name, Model[] Models);
    public record Picked(string Provider, string Model);
    public record Choice(string Provider, string Name, string Key);

    static readonly string file = Path.Combine(Node.Home, "model.json");
    static readonly ICredentialStore keys = CredentialManager.Create("xenon");
    static readonly JsonSerializerOptions web = new(JsonSerializerDefaults.Web);

    // Saved returns the saved model and its key, or null.
    public static Choice? Saved()
    {
        if (!File.Exists(file))
        {
            return null;
        }
        var picked = JsonSerializer.Deserialize<Picked>(File.ReadAllText(file), web)!;
        var key = keys.Get(picked.Provider, "key")?.Password;
        return key == null ? null : new Choice(picked.Provider, picked.Model, key);
    }

    public static Control View(Bind xenon, Action picked)
    {
        var providers = JsonSerializer.Deserialize<Provider[]>(xenon.Call("models", "{}"), web)!;
        var provider = new ComboBox { PlaceholderText = "Provider", ItemsSource = providers.Select(p => p.Name).ToArray() };
        var model = new ComboBox { PlaceholderText = "Model" };
        var key = new TextBox { PlaceholderText = "API key", PasswordChar = '•' };
        var save = new Button { Content = "Save" };
        provider.SelectionChanged += (_, _) =>
        {
            var p = providers[provider.SelectedIndex];
            model.ItemsSource = p.Models.Select(m => m.Name).ToArray();
        };
        save.Click += (_, _) =>
        {
            if (provider.SelectedIndex < 0 || model.SelectedIndex < 0 || string.IsNullOrWhiteSpace(key.Text))
            {
                return;
            }
            var p = providers[provider.SelectedIndex];
            var name = p.Models[model.SelectedIndex].Id;
            keys.AddOrUpdate(p.Id, "key", key.Text!);
            Directory.CreateDirectory(Node.Home);
            File.WriteAllText(file, JsonSerializer.Serialize(new Picked(p.Id, name), web));
            picked();
        };
        return new StackPanel
        {
            Spacing = 8,
            Children = { new TextBlock { Text = "Model", FontSize = 16 }, provider, model, key, save },
        };
    }
}
