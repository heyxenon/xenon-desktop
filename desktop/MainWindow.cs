using Avalonia;
using Avalonia.Controls;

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
        Width = 560;
        Height = 640;
        var page = new DockPanel { Margin = new Thickness(24) };
        DockPanel.SetDock(status, Dock.Top);
        page.Children.Add(status);
        page.Children.Add(body);
        Content = page;
        node.Started += OnStarted;
        node.Changed += Render;
        node.Chatted += (topic, json) => chat?.OnEvent(topic, json);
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

    void Render()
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
    }
}
