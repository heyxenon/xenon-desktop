using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Xenon;

// Joining signs this computer in to join the network.
sealed partial class Joining : UserControl
{
    Node? node;
    Uri? link;

    // Done is raised once the device is on the network.
    public event Action? Done;

    // General is raised when the person opens the General page.
    public event Action? General;

    public Joining()
    {
        InitializeComponent();
    }

    // The mark the splash lands on.
    public Control Mark => mark;

    public void Update(Node shown)
    {
        node = shown;
        var joined = shown.Name != null;
        if (joined && link != null)
        {
            link = null;
            Front();
        }
        ShowNetwork(shown);
        if (joined)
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

    void OnGeneral(object? sender, RoutedEventArgs e) => General?.Invoke();

    static void ShowOnly(Panel parts, Control part)
    {
        foreach (var child in parts.Children)
        {
            child.IsVisible = child == part;
        }
    }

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
}
