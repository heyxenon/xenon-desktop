using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Xenon;

// AddSections adds a way to answer and switches to it: a ChatGPT sign-in, a
// cloud provider's key, or a model that runs here. Go keeps the keys.
sealed partial class AddSections : UserControl
{
    // The provider of models that run on this computer.
    public const string Local = "local";

    Provider[] providers = [];
    Provider[] keyed = []; // the cloud providers, which take a key
    Account? offered; // the account this computer can sign in with, ChatGPT today
    bool local; // adding a model that runs here, not a cloud provider
    readonly Node node;
    readonly Action<string> onSaved; // with who answers now, in words
    readonly Action? onCancel;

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
        Choice.Save(choice, plan.Models[0].Name, account.Name, answer.Email);
    }

    // onCancel is null when there is nowhere to go back to.
    public AddSections(Node node, Action<string> onSaved, Action? onCancel = null)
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
        onSaved(Choice.SavedName()!);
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

    // Saved only once Go takes the model, so a model it refuses isn't kept.
    async void OnSave(object? sender, RoutedEventArgs e)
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
        Choice.Save(choice with { Key = null }, name, provider.Name);
        onSaved(Choice.SavedName()!);
    }
}
