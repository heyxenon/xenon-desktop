using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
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

    const string Local = "local"; // runs on this device and needs no key

    // Saved returns the saved model and its key, or null.
    public static Choice? Saved()
    {
        if (!File.Exists(file))
        {
            return null;
        }
        var picked = JsonSerializer.Deserialize<Picked>(File.ReadAllText(file), web)!;
        var key = picked.Provider == Local ? "" : keys.Get(picked.Provider, "key")?.Password;
        return key == null ? null : new Choice(picked.Provider, picked.Model, key);
    }

    public static Control View(Bind xenon, Action picked)
    {
        var providers = JsonSerializer.Deserialize<Provider[]>(xenon.Call("models", "{}"), web)!;
        var provider = new ComboBox { PlaceholderText = "Provider", ItemsSource = providers.Select(p => p.Name).ToArray() };
        var model = new ComboBox { PlaceholderText = "Model" };
        var key = new TextBox { PlaceholderText = "API key", PasswordChar = '•' };
        var search = new TextBox { PlaceholderText = "Search Hugging Face" };
        var failure = new TextBlock { Foreground = Brushes.Red, TextWrapping = TextWrapping.Wrap };
        var repos = new ComboBox { PlaceholderText = "Repo" };
        var quants = new ComboBox { PlaceholderText = "Quant" };
        var source = new TextBox { PlaceholderText = "Or a Hugging Face URL or org/repo:QUANT" };
        var huggingFace = new StackPanel { Spacing = 8, IsVisible = false, Children = { search, failure, repos, quants, source } };
        var save = new Button { Content = "Save" };
        provider.SelectionChanged += (_, _) =>
        {
            var p = providers[provider.SelectedIndex];
            model.ItemsSource = p.Models.Select(m => m.Name).ToArray();
            key.IsVisible = p.Id != Local;
            huggingFace.IsVisible = p.Id == Local;
        };
        async Task<string[]> Find(string call, object args)
        {
            try
            {
                var found = await Task.Run(() => xenon.Call(call, JsonSerializer.Serialize(args)));
                failure.Text = "";
                return JsonSerializer.Deserialize<string[]>(found)!;
            }
            catch (InvalidOperationException e)
            {
                failure.Text = e.Message;
                return [];
            }
        }
        search.KeyDown += async (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Enter || string.IsNullOrWhiteSpace(search.Text))
            {
                return;
            }
            quants.ItemsSource = null;
            repos.ItemsSource = await Find("search_models", new { query = search.Text.Trim() });
        };
        repos.SelectionChanged += async (_, _) =>
        {
            if (repos.SelectedItem is string repo)
            {
                quants.ItemsSource = await Find("quants", new { repo });
            }
        };
        quants.SelectionChanged += (_, _) =>
        {
            if (quants.SelectedItem is string quant)
            {
                source.Text = quant;
            }
        };
        save.Click += (_, _) =>
        {
            if (provider.SelectedIndex < 0)
            {
                return;
            }
            var p = providers[provider.SelectedIndex];
            var local = p.Id == Local;
            string? name = local && !string.IsNullOrWhiteSpace(source.Text) ? source.Text.Trim()
                : model.SelectedIndex >= 0 ? p.Models[model.SelectedIndex].Id : null;
            if (name == null)
            {
                return;
            }
            if (!local && string.IsNullOrWhiteSpace(key.Text))
            {
                return;
            }
            if (!local)
            {
                keys.AddOrUpdate(p.Id, "key", key.Text!);
            }
            Directory.CreateDirectory(Node.Home);
            File.WriteAllText(file, JsonSerializer.Serialize(new Picked(p.Id, name), web));
            picked();
        };
        return new StackPanel
        {
            Spacing = 8,
            Children = { new TextBlock { Text = "Model", FontSize = 16 }, provider, model, key, huggingFace, save },
        };
    }
}
