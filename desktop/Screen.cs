using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Xenon;

// Screen is the main window. It owns xenon for now; a background service will later.
sealed class Screen : Window
{
    record Peer(string Name, bool Online);

    public static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Xenon");

    readonly StackPanel status = new() { Spacing = 8, Margin = new Thickness(0, 0, 0, 16) };
    readonly ContentControl body = new();
    Bind? xenon;
    Chat? chat;
    string? error, link, name;
    Peer[] peers = [];

    public Screen()
    {
        Title = "xenon";
        Width = 560;
        Height = 640;
        var page = new DockPanel { Margin = new Thickness(24) };
        DockPanel.SetDock(status, Dock.Top);
        page.Children.Add(status);
        page.Children.Add(body);
        Content = page;
        Start();
    }

    void Start()
    {
        var model = ModelPicker.Saved();
        var settings = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["dir"] = Path.Combine(Home, "network"),
            ["hostname"] = Environment.MachineName.ToLowerInvariant(),
            ["label"] = Environment.MachineName,
            ["kind"] = "laptop",
            ["platform"] = OperatingSystem.IsWindows() ? "windows" : "linux",
            ["zone"] = Zone(),
            ["model"] = model,
            ["tools"] = Tools.Names,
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
        chat = new Chat(joining);
        body.Content = model == null ? ModelPicker.View(joining, Restart) : chat.View(() => body.Content = ModelPicker.View(joining, Restart));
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

    // Restart restarts xenon so it picks up a new model.
    void Restart()
    {
        name = null;
        xenon?.Stop();
        Start();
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
                Restart(); // signs in again
                return;
            case "step":
            case "done":
                chat?.OnEvent(topic, json.RootElement);
                return;
            case "tool":
                _ = Answer(json.RootElement.Clone());
                return;
        }
        Render();
    }

    async Task Answer(JsonElement call)
    {
        var answer = await Tools.Answer(call);
        xenon?.Call("result", answer);
    }

    void Render()
    {
        status.Children.Clear();
        if (error != null)
        {
            status.Children.Add(new TextBlock { Text = $"Couldn't join: {error}" });
        }
        else if (link != null)
        {
            var signIn = new Button { Content = "Sign in" };
            var url = new Uri(link);
            signIn.Click += (_, _) => Launcher.LaunchUriAsync(url);
            status.Children.Add(signIn);
        }
        else if (name == null)
        {
            status.Children.Add(new TextBlock { Text = "Joining…" });
        }
        else
        {
            status.Children.Add(new TextBlock { Text = $"This is {name}", FontSize = 20 });
            foreach (var peer in peers)
            {
                status.Children.Add(new TextBlock { Text = peer.Online ? $"{peer.Name} · online" : $"{peer.Name} · offline" });
            }
        }
    }

    // Zone returns the local time zone's IANA name, which is what Go expects.
    static string Zone()
    {
        var zone = TimeZoneInfo.Local;
        return zone.HasIanaId ? zone.Id : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : "UTC";
    }
}
