using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Xenon;

// ModelPicker adds a way to answer and switches to it: a ChatGPT sign-in, a
// cloud provider's key, or a model that runs here. Go keeps the keys; the
// choice is saved to model.json so xenon starts with it.
sealed partial class ModelPicker : UserControl
{
    // Provider and Model mirror Go's "models"; Picked mirrors model.json.
    public record Model(string Id, string Name);
    public record Provider(string Id, string Name, Model[] Models);
    // Name, ProviderName and Email are kept to show who answers: the model's
    // and provider's names, and the account signed in, if it is one.
    // ThinkOn is the device that answers instead, when there is one.
    record Picked(string? Provider, string? Model, string? Name = null, string? ThinkOn = null, string? ProviderName = null, string? Email = null);

    // Name is the model's ID, as Go's "model" setting expects. Key is only a
    // key the person just typed: Go keeps it, and finds it again itself.
    // ThinkOn names another device that answers for this one, which then
    // needs no model of its own. It matches Go's "Who".
    public record Choice(string? Provider, string? Name, string? Key = null, string? ThinkOn = null);

    // The provider of models that run on this computer.
    public const string Local = "local";

    static readonly string file = Path.Combine(Node.Home, "model.json");

    Provider[] providers = [];
    Provider[] keyed = []; // the cloud providers, which take a key
    Account? offered; // the account this computer can sign in with, ChatGPT today
    bool local; // adding a model that runs here, not a cloud provider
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

    // UseAccount signs in to account in the browser and answers with its
    // first model; signedIn runs as soon as the browser is done.
    public static async Task UseAccount(Node node, Account account, Action signedIn)
    {
        var xenon = node.Xenon!;
        var answer = await Task.Run(() => xenon.Call<Account>("account.signIn", new { provider = account.Provider }));
        if (answer.Problem is { } why)
        {
            throw new InvalidOperationException(GoJson.Say(why));
        }
        signedIn();
        var plan = (await Task.Run(() => xenon.Call<Provider[]>("models", new { }))).First(provider => provider.Id == account.Provider);
        var choice = new Choice(plan.Id, plan.Models[0].Id);
        await node.UseModel(choice);
        Save(choice, plan.Models[0].Name, account.Name, answer.Email);
    }

    // onCancel is null when there is nowhere to go back to.
    public ModelPicker(Node node, Action<string> onSaved, Action? onCancel = null)
    {
        InitializeComponent();
        this.node = node;
        this.onSaved = onSaved;
        this.onCancel = onCancel;
        cancel.IsVisible = onCancel != null;
        if (node.Xenon is { } xenon)
        {
            _ = ListProviders(xenon);
        }
    }

    async Task ListProviders(Bind xenon)
    {
        Account[] accounts;
        try
        {
            providers = await Task.Run(() => xenon.Call<Provider[]>("models", new { }));
            accounts = await Task.Run(() => xenon.Call<Account[]>("accounts", new { }));
        }
        catch (InvalidOperationException e)
        {
            Refuse(Words.Model.ListFailed(e.Message));
            return;
        }
        var accountProviders = accounts.Select(account => account.Provider).ToHashSet();
        keyed = providers.Where(provider => provider.Id != Local && !accountProviders.Contains(provider.Id)).ToArray();
        providerBox.ItemsSource = keyed.Select(provider => provider.Name).ToArray();
        offered = accounts.FirstOrDefault();
        if (offered != null)
        {
            account.Content = Words.Account.ContinueWith(offered.Name);
            account.IsVisible = true;
        }
    }

    // Does nothing until the providers are listed.
    public void FocusFirst() => (account.IsVisible ? (Control)account : providerBox).Focus();

    Provider? ChosenProvider => local
        ? providers.FirstOrDefault(provider => provider.Id == Local)
        : providerBox.SelectedIndex < 0 ? null : keyed[providerBox.SelectedIndex];

    // A provider's key kept already, which Go lists as a source, can stay.
    bool HasKey => ChosenProvider is { } provider && node.Sources.Any(s => s.Kind == "cloud" && s.Provider == provider.Id);

    async void OnAccount(object? sender, RoutedEventArgs e)
    {
        if (offered is not { } chosen)
        {
            return;
        }
        ways.IsVisible = false;
        refused.IsVisible = false;
        ShowLoading(Words.Account.WaitingFor(chosen.Name));
        try
        {
            await UseAccount(node, chosen, () => ShowLoading(Words.Model.Loading));
        }
        catch (InvalidOperationException failure)
        {
            loading.IsVisible = false;
            ways.IsVisible = true;
            Refuse(failure.Message);
            return;
        }
        loading.IsVisible = false;
        onSaved(SavedName()!);
    }

    void OnKeyWay(object? sender, RoutedEventArgs e) => Show(local: false);

    void OnLocalWay(object? sender, RoutedEventArgs e) => Show(local: true);

    // Show swaps the ways for the form of the one chosen.
    void Show(bool local)
    {
        this.local = local;
        ways.IsVisible = false;
        keyForm.IsVisible = !local;
        localPart.IsVisible = local;
        save.IsVisible = true;
        save.Content = local ? Words.Model.UseLocal : Words.Common.Save;
        save.IsEnabled = Ready();
        (local ? search : (Control)providerBox).Focus();
    }

    void OnProviderChanged(object? sender, SelectionChangedEventArgs e)
    {
        modelBox.ItemsSource = ChosenProvider?.Models.Select(model => model.Name).ToArray();
        modelBox.IsEnabled = ChosenProvider != null;
        keyBox.PlaceholderText = HasKey ? Words.Model.KeyEmptyKeeps : Words.Model.KeyPaste;
        save.IsEnabled = Ready();
    }

    void OnModelOrKeyChanged(object? sender, RoutedEventArgs e) => save.IsEnabled = Ready();

    bool Ready() => local
        ? !string.IsNullOrWhiteSpace(source.Text)
        : ChosenProvider != null && modelBox.SelectedIndex >= 0 && (HasKey || !string.IsNullOrWhiteSpace(keyBox.Text));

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
            Refuse(failed(failure.Message));
            return [];
        }
    }

    void Refuse(string why)
    {
        refused.Text = why;
        refused.IsVisible = true;
    }

    void ShowLoading(string? what)
    {
        loadingText.Text = what;
        loading.IsVisible = what != null;
    }

    // Go's status says how far a model that runs here has come.
    void ShowStatus() => ShowLoading(node.Status);

    void OnCancel(object? sender, RoutedEventArgs e) => onCancel?.Invoke();

    // A model file picked here goes into Go's models, then answers like one
    // found on Hugging Face.
    async void OnAddFile(object? sender, RoutedEventArgs e)
    {
        var picked = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions { Title = Words.Model.AddFile, AllowMultiple = true });
        var paths = picked.Select(file => file.TryGetLocalPath()).OfType<string>().ToArray();
        if (paths.Length == 0)
        {
            return;
        }
        addFile.IsEnabled = false;
        refused.IsVisible = false;
        copying.IsVisible = true;
        node.Changed += ShowCopied;
        try
        {
            source.Text = await node.AddFile(paths);
        }
        catch (InvalidOperationException failure)
        {
            Refuse(GoJson.Say(failure.Message));
            return;
        }
        finally
        {
            node.Changed -= ShowCopied;
            copying.IsVisible = false;
            addFile.IsEnabled = true;
        }
        await UseChosen();
    }

    void ShowCopied() => copied.Value = node.Adding;

    async void OnSave(object? sender, RoutedEventArgs e) => await UseChosen();

    // Saved only once Go takes the model, so a model it refuses isn't kept.
    async Task UseChosen()
    {
        var provider = ChosenProvider!;
        var (id, name) = local
            ? (source.Text!.Trim(), source.Text!.Trim())
            : (provider.Models[modelBox.SelectedIndex].Id, provider.Models[modelBox.SelectedIndex].Name);
        var typed = keyBox.Text?.Trim();
        var choice = new Choice(provider.Id, id, string.IsNullOrEmpty(typed) ? null : typed);
        save.IsEnabled = false;
        refused.IsVisible = false;
        node.Changed += ShowStatus;
        try
        {
            await node.UseModel(choice);
        }
        catch (InvalidOperationException failure)
        {
            Refuse(GoJson.Say(failure.Message));
            save.IsEnabled = Ready();
            return;
        }
        finally
        {
            node.Changed -= ShowStatus;
            loading.IsVisible = false;
        }
        Save(choice with { Key = null }, name, provider.Name);
        onSaved(SavedName()!);
    }
}
