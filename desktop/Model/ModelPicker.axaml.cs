using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using GitCredentialManager;

namespace Xenon;

// Saves the pick to model.json and the API key to the system credential store.
sealed partial class ModelPicker : UserControl
{
    // Provider and Model mirror Go's "models"; Picked mirrors model.json.
    public record Model(string Id, string Name);
    public record Provider(string Id, string Name, Model[] Models);
    // Name is the model's name as people see it, kept to show who answers.
    // Name, ProviderName and Email are kept to show who answers: the model's
    // and provider's names, and the account signed in, if it is one.
    // ThinkOn is the device that answers instead, when there is one.
    record Picked(string? Provider, string? Model, string? Name = null, string? ThinkOn = null, string? ProviderName = null, string? Email = null);

    // Name is the model's ID, as Go's "model" setting expects. A model from a
    // signed-in account, such as ChatGPT, has no key.
    // ThinkOn names another device that answers for this one, which then
    // needs no model of its own. It matches Go's "Who".
    public record Choice(string? Provider, string? Name, string? Key, string? ThinkOn = null);

    static readonly string file = Path.Combine(Node.Home, "model.json");
    static readonly ICredentialStore keys = CredentialManager.Create("xenon");

    Provider[] providers = [];
    HashSet<string> accounts = []; // the providers of accounts, which need no key
    readonly Node node;
    readonly Action<string> onSaved; // with who answers now, in words
    readonly Action? onCancel;

    public static Choice? Saved()
    {
        if (!File.Exists(file))
        {
            return null;
        }
        var saved = JsonSerializer.Deserialize<Picked>(File.ReadAllText(file), GoJson.Options)!;
        var key = saved.Provider is { } provider ? keys.Get(provider, "key")?.Password : null;
        return new Choice(saved.Provider, saved.Model, key, saved.ThinkOn);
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
        if (choice is { Provider: { } provider, Key: { } key })
        {
            keys.AddOrUpdate(provider, "key", key);
        }
        Directory.CreateDirectory(Node.Home);
        File.WriteAllText(file, JsonSerializer.Serialize(new Picked(choice.Provider, choice.Name, name, choice.ThinkOn, providerName, email), GoJson.Options));
    }

    // onCancel is null when there is no model to keep.
    public ModelPicker(Node node, Action<string> onSaved, Action? onCancel = null)
    {
        InitializeComponent();
        this.onSaved = onSaved;
        this.onCancel = onCancel;
        cancel.IsVisible = onCancel != null;
        current.Text = SavedName() ?? Words.Model.NothingAnswers;
        this.node = node;
        if (node.Xenon is { } xenon)
        {
            _ = ListProviders(xenon);
        }
    }

    async Task ListProviders(Bind xenon)
    {
        try
        {
            providers = await Task.Run(() => xenon.Call<Provider[]>("models", new { }));
            accounts = (await Task.Run(() => xenon.Call<Account[]>("accounts", new { }))).Select(account => account.Provider).ToHashSet();
        }
        catch (InvalidOperationException e)
        {
            failed.Text = Words.Model.ListFailed(e.Message);
            failed.IsVisible = true;
            return;
        }
        providerBox.ItemsSource = providers.Select(provider => provider.Name).ToArray();
        providerBox.IsEnabled = true;
        PickSaved();
        providerBox.Focus();
    }

    // PickSaved starts the boxes at the saved model, so saving again changes nothing.
    void PickSaved()
    {
        if (Saved() is not { } saved)
        {
            return;
        }
        providerBox.SelectedIndex = Array.FindIndex(providers, provider => provider.Id == saved.Provider);
        if (ChosenProvider is { } provider)
        {
            modelBox.SelectedIndex = Array.FindIndex(provider.Models, model => model.Id == saved.Name);
        }
    }

    // Does nothing until the providers are listed and the box is enabled.
    public void FocusFirst() => providerBox.Focus();

    Provider? ChosenProvider => providerBox.SelectedIndex < 0 ? null : providers[providerBox.SelectedIndex];

    // The provider of models that run on this computer.
    const string local = "local";

    bool Local => ChosenProvider?.Id == local;

    // A signed-in account's provider, or a model that runs here, needs no key.
    bool NeedsKey => ChosenProvider is not { } provider || !(accounts.Contains(provider.Id) || provider.Id == local);

    // A provider with a key kept already can keep it.
    bool HasKey => ChosenProvider is { } provider && keys.Get(provider.Id, "key") != null;

    void OnProviderChanged(object? sender, SelectionChangedEventArgs e)
    {
        modelBox.ItemsSource = ChosenProvider?.Models.Select(model => model.Name).ToArray();
        modelBox.IsEnabled = ChosenProvider != null;
        keyPart.IsVisible = NeedsKey;
        localPart.IsVisible = Local;
        save.Content = Local ? Words.Model.UseLocal : Words.Common.Save;
        keyBox.PlaceholderText = HasKey ? Words.Model.KeyEmptyKeeps : Words.Model.KeyPaste;
        save.IsEnabled = Ready();
    }

    void OnModelOrKeyChanged(object? sender, RoutedEventArgs e) => save.IsEnabled = Ready();

    bool Ready() => ChosenProvider != null && (modelBox.SelectedIndex >= 0 || Local && !string.IsNullOrWhiteSpace(source.Text))
        && (!NeedsKey || HasKey || !string.IsNullOrWhiteSpace(keyBox.Text));

    // Search finds models on Hugging Face as the person presses Enter.
    async void OnSearch(object? sender, KeyEventArgs e)
    {
        if (e.Key != Avalonia.Input.Key.Enter || string.IsNullOrWhiteSpace(search.Text))
        {
            return;
        }
        quants.ItemsSource = null;
        repos.ItemsSource = await Find("search_models", new { query = search.Text.Trim() }, Words.Model.SearchFailed);
        repos.IsEnabled = true;
    }

    async void OnRepo(object? sender, SelectionChangedEventArgs e)
    {
        if (repos.SelectedItem is string repo)
        {
            quants.ItemsSource = await Find("quants", new { repo }, Words.Model.QuantsFailed);
            quants.IsEnabled = true;
        }
    }

    // A size picked is the model to load, as its org/repo:QUANT name.
    void OnQuant(object? sender, SelectionChangedEventArgs e)
    {
        if (quants.SelectedItem is string quant)
        {
            source.Text = quant;
        }
    }

    async Task<string[]> Find(string call, object args, Func<string, string> failed)
    {
        refused.IsVisible = false;
        try
        {
            return await Task.Run(() => node.Xenon!.Call<string[]>(call, args));
        }
        catch (InvalidOperationException failure)
        {
            refused.Text = failed(failure.Message);
            refused.IsVisible = true;
            return [];
        }
    }

    // ShowLoading shows how far a model that runs here has come, from Go's status.
    void ShowLoading()
    {
        loadingText.Text = node.Status;
        loading.IsVisible = node.Status != null;
    }

    void OnCancel(object? sender, RoutedEventArgs e) => onCancel?.Invoke();

    // Kept only once Go takes the model, so a key it refuses isn't saved.
    async void OnSave(object? sender, RoutedEventArgs e)
    {
        var provider = ChosenProvider!;
        // A link or name typed for a model that runs here wins over the list.
        var (id, name) = Local && !string.IsNullOrWhiteSpace(source.Text)
            ? (source.Text.Trim(), source.Text.Trim())
            : (provider.Models[modelBox.SelectedIndex].Id, provider.Models[modelBox.SelectedIndex].Name);
        var typed = keyBox.Text?.Trim();
        var key = !NeedsKey ? null : string.IsNullOrEmpty(typed) ? keys.Get(provider.Id, "key")?.Password : typed;
        save.IsEnabled = false;
        refused.IsVisible = false;
        var choice = new Choice(provider.Id, id, key);
        node.Changed += ShowLoading;
        try
        {
            await node.UseModel(choice);
        }
        catch (InvalidOperationException failure)
        {
            refused.Text = failure.Message;
            refused.IsVisible = true;
            save.IsEnabled = Ready();
            return;
        }
        finally
        {
            node.Changed -= ShowLoading;
            loading.IsVisible = false;
        }
        Save(choice, name, provider.Name);
        current.Text = SavedName();
        onSaved(SavedName()!);
    }
}
