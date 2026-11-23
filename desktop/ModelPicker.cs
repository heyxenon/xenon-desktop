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

    static readonly string file = Path.Combine(Screen.Home, "model.json");
    static readonly ICredentialStore keys = CredentialManager.Create("xenon");
    static readonly JsonSerializerOptions web = new(JsonSerializerDefaults.Web);

    // Saved returns the saved model and its key, or null.
    public static object? Saved()
    {
        if (!File.Exists(file))
        {
            return null;
        }
        var picked = JsonSerializer.Deserialize<Picked>(File.ReadAllText(file), web)!;
        var key = keys.Get(picked.Provider, "key")?.Password;
        return key == null ? null : new { provider = picked.Provider, name = picked.Model, key };
    }

    public static Control View(Bind xenon, Action picked)
    {
        var providers = JsonSerializer.Deserialize<Provider[]>(xenon.Call("models", "{}"), web)!;
        var provider = new ComboBox { PlaceholderText = "Provider", ItemsSource = providers.Select(p => p.Name).ToArray() };
        var model = new ComboBox { PlaceholderText = "Model" };
        var key = new TextBox { PlaceholderText = "API key", PasswordChar = '•' };
        var save = new Button { Content = "Save" };
        provider.SelectionChanged += (_, _) => model.ItemsSource = providers[provider.SelectedIndex].Models.Select(m => m.Name).ToArray();
        save.Click += (_, _) =>
        {
            if (provider.SelectedIndex < 0 || model.SelectedIndex < 0 || string.IsNullOrWhiteSpace(key.Text))
            {
                return;
            }
            var p = providers[provider.SelectedIndex];
            keys.AddOrUpdate(p.Id, "key", key.Text);
            Directory.CreateDirectory(Screen.Home);
            File.WriteAllText(file, JsonSerializer.Serialize(new Picked(p.Id, p.Models[model.SelectedIndex].Id), web));
            picked();
        };
        return new StackPanel
        {
            Spacing = 8,
            Children = { new TextBlock { Text = "Model", FontSize = 16 }, provider, model, key, save },
        };
    }
}
