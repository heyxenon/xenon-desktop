using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Xenon;

// MainWindow is xenon's window, a view of the node. Closing it hides it.
sealed class MainWindow : Window
{
    readonly Node node;
    readonly StackPanel status = new() { Spacing = 8, Margin = new Thickness(0, 0, 0, 16) };
    readonly ContentControl body = new();
    Chat? chat;

    public MainWindow(Node node)
    {
        this.node = node;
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
                status.Children.Add(new TextBlock { Text = peer.Online ? $"{peer.Name} · online" : $"{peer.Name} · offline" });
            }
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
