using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Xenon;

// Screen is the main window. It owns xenon for now; a background service will later.
sealed class Screen : Window
{
    record Peer(string Name, bool Online);

    readonly StackPanel panel = new() { Margin = new Thickness(24), Spacing = 8 };
    Bind? xenon;
    string? error, link, name;
    Peer[] peers = [];

    public Screen()
    {
        Title = "xenon";
        Width = 480;
        Height = 360;
        Content = panel;
        Start();
    }

    void Start()
    {
        var settings = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["dir"] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Xenon", "network"),
            ["hostname"] = Environment.MachineName.ToLowerInvariant(),
            ["label"] = Environment.MachineName,
            ["kind"] = "laptop",
            ["platform"] = OperatingSystem.IsWindows() ? "windows" : "linux",
        });
        try
        {
            xenon = new Bind(settings, (topic, body) => Dispatcher.UIThread.Post(() => OnEvent(topic, body)));
        }
        catch (InvalidOperationException e)
        {
            error = e.Message;
            Render();
            return;
        }
        var joining = xenon;
        Task.Run(() =>
        {
            try
            {
                joining.Start();
            }
            catch (InvalidOperationException e)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    error = e.Message;
                    Render();
                });
            }
        });
        Render();
    }

    protected override void OnClosed(EventArgs e)
    {
        xenon?.Stop();
        base.OnClosed(e);
    }

    void OnEvent(string topic, string body)
    {
        using var json = JsonDocument.Parse(body);
        switch (topic)
        {
            case "link":
                link = json.RootElement.GetProperty("link").GetString();
                break;
            case "up":
                link = null;
                name = json.RootElement.GetProperty("Name").GetString();
                break;
            case "peers":
                peers = json.Deserialize<Peer[]>() ?? [];
                break;
            case "removed":
                name = null;
                xenon?.Stop();
                Start(); // signs in again
                return;
        }
        Render();
    }

    void Render()
    {
        panel.Children.Clear();
        if (error != null)
        {
            panel.Children.Add(new TextBlock { Text = $"Couldn't join: {error}" });
        }
        else if (link != null)
        {
            var signIn = new Button { Content = "Sign in" };
            var url = new Uri(link);
            signIn.Click += (_, _) => Launcher.LaunchUriAsync(url);
            panel.Children.Add(signIn);
        }
        else if (name == null)
        {
            panel.Children.Add(new TextBlock { Text = "Joining…" });
        }
        else
        {
            panel.Children.Add(new TextBlock { Text = $"This is {name}", FontSize = 20 });
            foreach (var peer in peers)
            {
                panel.Children.Add(new TextBlock { Text = peer.Online ? $"{peer.Name} · online" : $"{peer.Name} · offline" });
            }
        }
    }
}
