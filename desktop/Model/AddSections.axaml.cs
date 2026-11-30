using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Xenon;

// Adding a way to answer also switches to it; Go keeps the keys.
sealed partial class AddSections : UserControl
{
    readonly Node node;
    readonly Action? cancel; // closes them, when there's a model already
    readonly Action picked;
    Provider[] keyed = []; // the cloud providers, which take a key
    Account? offered; // an account to sign in with, ChatGPT today, until it's signed in
    Provider.Model[] local = []; // the models xenon offers to run on this computer
    bool cancelled; // the person cancelled the sign-in under way

    public AddSections(Node node, Action? cancel, Action picked)
    {
        InitializeComponent();
        this.node = node;
        this.cancel = cancel;
        this.picked = picked;
        top.IsVisible = cancel != null;
        node.Changed += ListLocal; // a model downloaded or removed meanwhile
        DetachedFromVisualTree += (_, _) => node.Changed -= ListLocal;
        _ = List();
    }

    async Task List()
    {
        await node.ListProviders();
        Account[] accounts;
        try
        {
            accounts = await Task.Run(() => node.Xenon!.Call<Account[]>("accounts", new { }));
        }
        catch (InvalidOperationException e)
        {
            Refuse(Words.Model.ListFailed(e.Message));
            return;
        }
        var signIns = accounts.Select(account => account.Provider).ToHashSet();
        keyed = node.Providers.Where(provider => !signIns.Contains(provider.Id) && provider.Id != "local").ToArray();
        local = node.Providers.FirstOrDefault(provider => provider.Id == "local")?.Models ?? [];
        ListLocal();
        providerBox.ItemsSource = keyed.Select(provider => provider.Name).ToArray();
        offered = accounts.FirstOrDefault(account => account.Email == null);
        accountSection.IsVisible = offered != null;
        if (offered != null)
        {
            signIn.Content = Words.Account.ContinueWith(offered.Name);
            signingInText.Text = Words.Account.WaitingFor(offered.Name);
        }
    }

    // Those not here yet.
    void ListLocal()
    {
        var models = local.Where(model => !node.Sources.Any(source => source.Kind == "local" && source.Model == model.Id)).ToArray();
        localSection.IsVisible = models.Length > 0;
        localModels.Children.Clear();
        foreach (var model in models)
        {
            var row = new ChoiceRow(model.Name, null, ChoiceMark.None);
            row.Click += (_, _) => UseLocal(model);
            localModels.Children.Add(row);
        }
    }

    async void UseLocal(Provider.Model model)
    {
        refused.IsVisible = false;
        try
        {
            await node.UseModel(new Choice("local", model.Id));
        }
        catch (InvalidOperationException failure)
        {
            Refuse(failure.Message);
            return;
        }
        picked();
    }

    void OnCancel(object? sender, RoutedEventArgs e) => cancel?.Invoke();

    // Signing in can take minutes in the browser; the account's first model
    // then answers.
    async void OnSignIn(object? sender, RoutedEventArgs e)
    {
        if (offered is not { } chosen)
        {
            return;
        }
        cancelled = false;
        signInFailed.IsVisible = false;
        ShowSigningIn(true);
        try
        {
            await UseAccount(chosen);
        }
        catch (InvalidOperationException failure)
        {
            ShowSigningIn(false);
            if (!cancelled)
            {
                signInFailed.Text = failure.Message;
                signInFailed.IsVisible = true;
            }
            return;
        }
        ShowSigningIn(false);
        picked();
    }

    async Task UseAccount(Account chosen)
    {
        var xenon = node.Xenon!;
        var answer = await Task.Run(() => xenon.Call<Account>("account.signIn", new { provider = chosen.Provider }));
        if (answer.Problem is { } why)
        {
            throw new InvalidOperationException(GoJson.Say(why));
        }
        // The browser had the front.
        (TopLevel.GetTopLevel(this) as Window)?.Activate();
        // The account's models join the list once it's signed in.
        var plan = (await Task.Run(() => xenon.Call<Provider[]>("models", new { }))).First(provider => provider.Id == chosen.Provider);
        await node.UseModel(new Choice(plan.Id, plan.Models[0].Id));
    }

    async void OnCancelSignIn(object? sender, RoutedEventArgs e)
    {
        cancelled = true;
        ShowSigningIn(false);
        try
        {
            await Task.Run(() => node.Xenon!.Call<JsonElement>("account.cancel", new { provider = offered!.Provider }));
        }
        catch (InvalidOperationException)
        {
            // The sign-in had ended already.
        }
    }

    void ShowSigningIn(bool on)
    {
        signIn.IsVisible = !on;
        signingIn.IsVisible = on;
    }

    Provider? ChosenProvider => providerBox.SelectedIndex < 0 ? null : keyed[providerBox.SelectedIndex];

    // Go keeps a key for each provider listed as a cloud source, so an empty field keeps it.
    bool KeySaved => ChosenProvider is { } provider && node.Sources.Any(source => source.Kind == "cloud" && source.Provider == provider.Id);

    void OnProviderChanged(object? sender, SelectionChangedEventArgs e)
    {
        keyFields.IsVisible = ChosenProvider != null;
        modelBox.ItemsSource = ChosenProvider?.Models.Select(model => model.Name).ToArray();
        modelBox.SelectedIndex = 0;
        keyBox.PlaceholderText = KeySaved ? Words.Model.KeyEmptyKeeps : Words.Model.KeyPaste;
        save.IsEnabled = Ready();
    }

    void OnModelOrKeyChanged(object? sender, RoutedEventArgs e) => save.IsEnabled = Ready();

    bool Ready() => ChosenProvider != null && modelBox.SelectedIndex >= 0 && (KeySaved || !string.IsNullOrWhiteSpace(keyBox.Text));

    async void OnSave(object? sender, RoutedEventArgs e)
    {
        var provider = ChosenProvider!;
        var typed = keyBox.Text?.Trim();
        save.IsEnabled = false;
        refused.IsVisible = false;
        try
        {
            await node.UseModel(new Choice(provider.Id, provider.Models[modelBox.SelectedIndex].Id, string.IsNullOrEmpty(typed) ? null : typed));
        }
        catch (InvalidOperationException failure)
        {
            Refuse(failure.Message);
            save.IsEnabled = Ready();
            return;
        }
        keyBox.Text = "";
        picked();
    }

    void Refuse(string why)
    {
        refused.Text = why;
        refused.IsVisible = true;
    }
}
