using System.Text.Json;
using Avalonia.Controls;

namespace Xenon;

// Adding a way to answer also switches to it.
sealed partial class AddSections : UserControl
{
    readonly Node node;
    readonly Action<string, Control> open; // shows a way to add on its own page
    readonly Action close;
    Account? offered; // an account to sign in with, ChatGPT today, until it's signed in
    bool signingIn;
    bool cancelled; // the person cancelled the sign-in under way
    string? signInFailed;

    public AddSections(Node node, Action<string, Control> open, Action close)
    {
        InitializeComponent();
        this.node = node;
        this.open = open;
        this.close = close;
        Show();
        _ = ListAccounts();
    }

    async Task ListAccounts()
    {
        try
        {
            var accounts = await Task.Run(() => node.Xenon!.Call<Account[]>("accounts", new { }));
            offered = accounts.FirstOrDefault(account => account.Email == null);
        }
        catch (InvalidOperationException)
        {
            offered = null; // the key and the download still work
        }
        Show();
    }

    void Show()
    {
        rows.Children.Clear();
        if (offered is { } account)
        {
            ChoiceRow.AddTo(rows, SignInRow(account));
        }
        var key = new ChoiceRow(Words.Model.UseKey, null, ChoiceMark.None).Lead("IconKey").Trailing(ChoiceRow.Chevron());
        key.Click += (_, _) => open(Words.Model.UseKey, new KeyForm(node, close));
        ChoiceRow.AddTo(rows, key);
        var download = new ChoiceRow(Words.Model.Download, null, ChoiceMark.None).Lead("IconDownload").Trailing(ChoiceRow.Chevron());
        download.Click += (_, _) => open(Words.Model.Download, new DownloadList(node));
        ChoiceRow.AddTo(rows, download);
    }

    ChoiceRow SignInRow(Account account)
    {
        var detail = signingIn ? Words.Account.WaitingFor(account.Name) : signInFailed;
        var row = new ChoiceRow(Words.Account.SignInWith(account.Name), detail, ChoiceMark.None, failed: !signingIn && signInFailed != null).Lead("IconPerson");
        if (signingIn)
        {
            var cancel = new Button { Content = Words.Common.Cancel };
            cancel.Click += OnCancelSignIn;
            row.Trailing(cancel);
        }
        else
        {
            row.Trailing(ChoiceRow.Chevron());
            row.Click += (_, _) => SignIn(account);
        }
        return row;
    }

    // Signing in can take minutes in the browser; the account's first model
    // then answers.
    async void SignIn(Account account)
    {
        cancelled = false;
        signInFailed = null;
        signingIn = true;
        Show();
        try
        {
            await UseAccount(account);
            offered = null;
        }
        catch (InvalidOperationException failure)
        {
            if (!cancelled)
            {
                signInFailed = failure.Message;
            }
        }
        signingIn = false;
        Show();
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
        var plan = (await Task.Run(() => xenon.Call<Provider[]>("models", new { }))).FirstOrDefault(provider => provider.Id == chosen.Provider);
        if (plan?.Models.FirstOrDefault() is not { } first)
        {
            throw new InvalidOperationException(Words.Account.SignInFailed(chosen.Name));
        }
        await node.UseModel(new Choice(plan.Id, first.Id));
    }

    async void OnCancelSignIn(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true; // not a click on the row
        cancelled = true;
        signingIn = false;
        Show();
        try
        {
            await Task.Run(() => node.Xenon!.Call<JsonElement>("account.cancel", new { provider = offered!.Provider }));
        }
        catch (InvalidOperationException)
        {
            // The sign-in had ended already.
        }
    }
}
