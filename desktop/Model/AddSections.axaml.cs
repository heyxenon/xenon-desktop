using Avalonia.Controls;

namespace Xenon;

// Adding a way to answer also switches to it.
sealed partial class AddSections : UserControl
{
    readonly Node node;
    readonly Action<string, Control> open; // shows a way to add on its own page
    readonly Action close;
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
        node.Changed += Show; // a sign-in or sign-out
        DetachedFromVisualTree += (_, _) => node.Changed -= Show;
        _ = node.ListAccounts();
    }

    // ChatGPT, until it's signed in.
    Account? Offered => node.Accounts.FirstOrDefault(account => account.Provider == "chatgpt" && account.Email == null);

    void Show()
    {
        rows.Children.Clear();
        if (Offered is { } account)
        {
            ChoiceRow.AddTo(rows, SignInRow(account));
        }
        var key = new ChoiceRow(Words.Model.UseKey, null, ChoiceMark.None).Lead("IconKey").Trailing(ChoiceRow.Chevron());
        key.Click += (_, _) => open(Words.Model.UseKey, new KeyForm(node, close));
        ChoiceRow.AddTo(rows, key);
        var server = new ChoiceRow(Words.Model.UseServer, null, ChoiceMark.None).Lead("IconKey").Trailing(ChoiceRow.Chevron());
        server.Click += (_, _) => open(Words.Model.UseServer, new EndpointFormView(node, close));
        ChoiceRow.AddTo(rows, server);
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
            cancel.Click += (_, e) =>
            {
                e.Handled = true; // not a click on the row
                CancelSignIn(account);
            };
            row.Trailing(cancel);
        }
        else
        {
            row.Trailing(ChoiceRow.Chevron());
            row.Click += (_, _) => SignIn(account);
        }
        return row;
    }

    async void SignIn(Account account)
    {
        cancelled = false;
        signInFailed = null;
        signingIn = true;
        Show();
        try
        {
            await node.UseAccount(account.Provider);
            // The browser had the front.
            (TopLevel.GetTopLevel(this) as Window)?.Activate();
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

    async void CancelSignIn(Account account)
    {
        cancelled = true;
        signingIn = false;
        Show();
        await node.CancelSignIn(account.Provider);
    }
}
