using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Xenon;

// Account is a sign-in with a subscription, as Go's "account" calls answer
// it; Problem is a word, said through GoJson.Say.
record Account(string Provider, string Name, string? Email, JsonElement? Problem);

sealed partial class Onboarding : UserControl
{
    Node? node;
    Uri? link;
    bool decided; // who answers is chosen, or left for later
    bool cancelled; // the person cancelled the account sign-in under way
    Account? offered; // the account the screen offers to sign in with
    Bind? asked; // the Bind whose accounts were asked for

    // Done is raised once the device is on the network and who answers is decided.
    public event Action? Done;

    public Onboarding()
    {
        InitializeComponent();
        ShowAnswer(choices);
    }

    // The mark the splash lands on.
    public Control Mark => mark;

    // Signing in comes first, then who answers, asked only on a device that
    // hasn't been welcomed; one that signs in again keeps its choice.
    public void Update(Node shown, bool welcomed)
    {
        if (shown.Xenon is { } xenon && xenon != asked)
        {
            asked = xenon;
            _ = OfferAccount(xenon);
        }
        node = shown;
        var joined = shown.Name != null;
        if (joined && link != null)
        {
            link = null;
            Front();
        }
        title.Text = joined ? Words.Model.WhoAnswers : Words.Join.AboutComputer;
        signInScreen.IsVisible = !joined;
        whoAnswers.IsVisible = joined && !welcomed;
        decided |= welcomed;
        ShowNetwork(shown);
        if (otherDevices.IsVisible)
        {
            ShowAnswering();
        }
        if (joined && decided)
        {
            Done?.Invoke();
        }
    }

    // The person signed in in the browser, so xenon comes back by itself.
    void Front()
    {
        if (TopLevel.GetTopLevel(this) is not Window window)
        {
            return;
        }
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }
        window.Activate();
    }

    // Shows the most urgent part: an error, then a sign-in link, then joining.
    void ShowNetwork(Node shown)
    {
        if (shown.Error != null)
        {
            why.Text = shown.Error;
            ShowOnly(network, failed);
        }
        else if (shown.Link != null)
        {
            // A new link is a new sign-in, so it hasn't been opened yet.
            if (link?.ToString() != shown.Link)
            {
                waiting.IsVisible = false;
                Dispatcher.UIThread.Post(() => signInButton.Focus(), DispatcherPriority.Loaded);
            }
            link = new Uri(shown.Link);
            ShowOnly(network, signIn);
        }
        else
        {
            ShowOnly(network, joining);
        }
    }

    static void ShowOnly(Panel parts, Control part)
    {
        foreach (var child in parts.Children)
        {
            child.IsVisible = child == part;
        }
    }

    void ShowAnswer(Control part) => ShowOnly(answers, part);

    // Signing in happens in the browser, so the screen says it's waiting.
    void OnSignIn(object? sender, RoutedEventArgs e)
    {
        if (link != null)
        {
            _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(link);
            waiting.IsVisible = true;
        }
    }

    void OnTryAgain(object? sender, RoutedEventArgs e) => node?.Restart();

    // OfferAccount offers the first account Go can sign in with, ChatGPT today.
    async Task OfferAccount(Bind xenon)
    {
        try
        {
            offered = (await Task.Run(() => xenon.Call<Account[]>("accounts", new { }))).FirstOrDefault();
        }
        catch (InvalidOperationException)
        {
            return; // no accounts to offer; the other ways remain
        }
        if (offered != null)
        {
            account.Content = Words.Account.ContinueWith(offered.Name);
            accountWaitingText.Text = Words.Account.WaitingFor(offered.Name);
            AutomationProperties.SetName(accountProgress, accountWaitingText.Text);
            accountFailedText.Text = Words.Account.SignInFailed(offered.Name);
            account.IsVisible = true;
        }
    }

    // The sign-in can take minutes in the browser, so it runs off the UI
    // thread; the account's first model is then the one xenon thinks with.
    async void OnSignInAccount(object? sender, RoutedEventArgs e)
    {
        if (node?.Xenon is not { } xenon || offered is not { } account)
        {
            return;
        }
        cancelled = false;
        ShowAnswer(accountWaiting);
        try
        {
            var signedIn = await Task.Run(() => xenon.Call<Account>("account.signIn", new { provider = account.Provider }));
            if (signedIn.Problem is { } why)
            {
                throw new InvalidOperationException(GoJson.Say(why));
            }
            Front();
            var plan = (await Task.Run(() => xenon.Call<ModelPicker.Provider[]>("models", new { }))).First(provider => provider.Id == account.Provider);
            var model = plan.Models[0];
            var choice = new ModelPicker.Choice(plan.Id, model.Id, Key: null);
            await node.UseModel(choice);
            ModelPicker.Save(choice, model.Name, account.Name, signedIn.Email);
            Decide(ModelPicker.SavedName()!);
        }
        catch (InvalidOperationException failure)
        {
            if (cancelled)
            {
                ShowAnswer(choices);
                return;
            }
            problem.Text = failure.Message;
            ShowAnswer(accountFailed);
        }
    }

    async void OnCancelAccount(object? sender, RoutedEventArgs e)
    {
        cancelled = true;
        ShowAnswer(choices);
        if (node?.Xenon is not { } xenon || offered is null)
        {
            return;
        }
        try
        {
            await Task.Run(() => xenon.Call<JsonElement>("account.cancel", new { provider = offered.Provider }));
        }
        catch (InvalidOperationException)
        {
            // The sign-in had ended already.
        }
    }

    void OnOtherWays(object? sender, RoutedEventArgs e)
    {
        if (node is { Xenon: not null })
        {
            picker.Content = new ModelPicker(node, Decide, () => ShowAnswer(choices));
            ShowAnswer(picker);
        }
    }

    // No device says it answers yet, so there is none to pick.
    void OnAnotherDevice(object? sender, RoutedEventArgs e)
    {
        ShowAnswering();
        ShowAnswer(otherDevices);
    }

    // ShowAnswering lists the devices that answer with a model of their own;
    // only those can be thought on.
    void ShowAnswering()
    {
        var answering = node?.Peers.Where(peer => !string.IsNullOrEmpty(peer.State?.Model)).ToArray() ?? [];
        answeringDevices.ItemsSource = answering;
        noneAnswers.IsVisible = answering.Length == 0;
    }

    // Thinking on another device keeps this one's own model, if any, as Go
    // replaces the whole choice.
    async void OnThinkOn(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not Peer peer || node == null)
        {
            return;
        }
        var own = ModelPicker.Saved();
        var choice = new ModelPicker.Choice(own?.Provider, own?.Name, own?.Key, peer.Name);
        try
        {
            await node.UseModel(choice);
        }
        catch (InvalidOperationException failure)
        {
            thinkOnFailed.Text = failure.Message;
            thinkOnFailed.IsVisible = true;
            return;
        }
        ModelPicker.Save(choice, peer.Shown);
        Decide(Words.Start.UseAiOn(peer.Shown));
    }

    void OnLater(object? sender, RoutedEventArgs e) => Decide(Words.Model.NothingAnswers);

    void OnBack(object? sender, RoutedEventArgs e)
    {
        decided = false;
        ShowAnswer(choices);
    }

    void Decide(string what)
    {
        decided = true;
        decidedText.Text = what;
        ShowAnswer(decision);
        if (node != null)
        {
            Update(node, welcomed: false);
        }
    }
}
