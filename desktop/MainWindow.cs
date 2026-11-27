using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Xenon;

// MainWindow is xenon's window, a view of the node. Closing it hides it.
sealed class MainWindow : Window
{
    readonly Node node;
    readonly Screens screens;
    readonly StackPanel status = new() { Spacing = 8, Margin = new Thickness(0, 0, 0, 16) };
    readonly ContentControl body = new();
    Chat? chat;

    public MainWindow(Node node, Screens screens)
    {
        this.node = node;
        this.screens = screens;
        Title = "xenon";
        Icon = new WindowIcon(typeof(MainWindow).Assembly.GetManifestResourceStream("app-icon-256.png")!);
        Width = 560;
        Height = 640;
        var page = new DockPanel { Margin = new Thickness(24) };
        DockPanel.SetDock(status, Dock.Top);
        page.Children.Add(status);
        page.Children.Add(body);
        Content = page;
        node.Started += OnStarted;
        node.Changed += Render;
        screens.Changed += Render;
        node.Chatted += OnChatted;
        Xenon.Cursor.ActingChanged += Render;
        OnStarted();
        Render();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    // A window closed for good, as from outside xenon, stops following the node.
    protected override void OnClosed(EventArgs e)
    {
        node.Started -= OnStarted;
        node.Changed -= Render;
        screens.Changed -= Render;
        node.Chatted -= OnChatted;
        Xenon.Cursor.ActingChanged -= Render;
        base.OnClosed(e);
    }

    void OnChatted(string topic, JsonElement json) => chat?.OnEvent(topic, json);

    void OnStarted()
    {
        if (node.Xenon is not { } xenon)
        {
            return;
        }
        chat = new Chat(xenon);
        void Pick() => body.Content = ModelPicker.View(xenon, node.Restart);
        if (node.HasModel)
        {
            body.Content = chat.View(Pick);
        }
        else
        {
            Pick();
        }
    }

    // FocusInput puts the keyboard focus in the chat's message box, when the chat is showing.
    public void FocusInput() => chat?.FocusInput();

    // A peer, with a way to see its screen while it's online; one that
    // doesn't share says so when it's tried.
    Control PeerRow(Node.Peer peer)
    {
        var name = new TextBlock { Text = peer.Online ? $"{peer.Name} · online" : $"{peer.Name} · offline", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        if (!peer.Online)
        {
            return name;
        }
        var see = new Button { Content = "See screen" };
        see.Click += (_, _) => _ = screens.Watch(peer.Name);
        return new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Children = { name, see } };
    }

    // RenderScreen shows the sharing setting, who watches this screen and
    // who controls this computer, each with a way to end it.
    void RenderScreen()
    {
        var share = new CheckBox { Content = "Show this screen to my devices", IsChecked = node.Sharing };
        share.IsCheckedChanged += (_, _) => _ = screens.Share(share.IsChecked == true);
        status.Children.Add(share);
        if (screens.Watchers.Length > 0)
        {
            var stop = new Button { Content = "Stop showing" };
            stop.Click += (_, _) => _ = screens.StopShowing();
            status.Children.Add(new TextBlock { Text = $"Showing this computer on {string.Join(", ", screens.Watchers)}" });
            status.Children.Add(stop);
        }
        if (node.ControlledBy is { } by)
        {
            var stop = new Button { Content = "Stop" };
            stop.Click += (_, _) => _ = screens.StopControl();
            status.Children.Add(new TextBlock { Text = $"Controlled by {by}" });
            status.Children.Add(stop);
        }
    }

    // Render shows the node's state above the chat, why the xenon shortcut
    // doesn't work when it doesn't, and that xenon is acting where its cursor can't show.
    public void Render()
    {
        status.Children.Clear();
        if (node.Error != null)
        {
            status.Children.Add(new TextBlock { Text = $"Couldn't join: {node.Error}." });
        }
        else if (node.Link != null)
        {
            var signIn = new Button { Content = "Sign in" };
            var url = new Uri(node.Link);
            signIn.Click += (_, _) => Launcher.LaunchUriAsync(url);
            status.Children.Add(signIn);
        }
        else if (node.Name == null)
        {
            status.Children.Add(new TextBlock { Text = "Joining…" });
        }
        else
        {
            status.Children.Add(new TextBlock { Text = $"This is {node.Name}", FontSize = 20 });
            foreach (var peer in node.Peers)
            {
                status.Children.Add(PeerRow(peer));
            }
            RenderScreen();
        }
        if (GlobalShortcut.Problem != null)
        {
            status.Children.Add(new TextBlock { Text = GlobalShortcut.Problem, TextWrapping = TextWrapping.Wrap });
        }
        if (Xenon.Cursor.Acting)
        {
            status.Children.Add(new TextBlock { Text = "xenon is acting on the screen." });
        }
    }
}
