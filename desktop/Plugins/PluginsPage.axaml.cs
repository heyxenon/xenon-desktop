using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using System.Text.Json;

namespace Xenon;

// draftChat opens a new chat with text for the person to send; chatOf finds the chat with a title, and seeChat opens it.
sealed partial class PluginsPage : UserControl
{
    readonly Node node;
    readonly Action<string> draftChat;
    readonly Func<string, string?> chatOf;
    readonly Action<string> seeChat;
    readonly Control list;

    // The latest listing, and the plugin opened from it, as its device and name.
    Everywhere? latest;
    (string Device, string Name)? opened;
    string? shown; // what the open page was built from, so it is only built again when that changes

    public PluginsPage(Node node, Action<string> draftChat, Func<string, string?> chatOf, Action<string> seeChat)
    {
        InitializeComponent();
        this.node = node;
        this.draftChat = draftChat;
        this.chatOf = chatOf;
        this.seeChat = seeChat;
        list = (Control)Content!;
        Load();
        node.PluginsChanged += Load;
        DetachedFromVisualTree += (_, _) => node.PluginsChanged -= Load;
    }

    // Load lists every device's plugins again; when that fails, the page keeps what it had.
    async void Load()
    {
        if (node.Xenon is not { } xenon)
        {
            return;
        }
        try
        {
            Show(await xenon.CallAsync<Everywhere>("plugins.everywhere", new { }));
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
        }
    }

    void Show(Everywhere everywhere)
    {
        latest = everywhere;
        pause.IsChecked = everywhere.Paused;
        pausedLine.IsVisible = everywhere.Paused;
        devices.Children.Clear();
        for (var i = 0; i < everywhere.Devices.Length; i++)
        {
            if (Section(everywhere.Devices[i], here: i == 0, everywhere.Paused) is { } section)
            {
                devices.Children.Add(section);
            }
        }
        none.IsVisible = everywhere.Devices.All(device => device.Plugins.Length == 0);
        if (opened is { } key)
        {
            ShowOpened(key, everywhere);
        }
    }

    // The opened plugin as it is now, or the list when it is gone.
    void ShowOpened((string Device, string Name) key, Everywhere everywhere)
    {
        var at = everywhere.Devices.FirstOrDefault(device => device.Device == key.Device);
        if (at?.Plugins.FirstOrDefault(plugin => plugin.Name == key.Name) is not { } plugin)
        {
            Close();
            return;
        }
        var target = at == everywhere.Devices[0] ? null : at.Device;
        var chat = target == null && plugin.Prompt != null ? chatOf(plugin.Title) : null;
        var built = JsonSerializer.Serialize((plugin, everywhere.Paused, chat));
        if (Content is PluginDetail && built == shown)
        {
            return;
        }
        shown = built;
        Content = new PluginDetail(plugin, target, everywhere.Paused, node, Close, Try, draftChat, chat == null ? null : () => seeChat(chat));
    }

    void Open(string device, string name)
    {
        opened = (device, name);
        ShowOpened(opened.Value, latest!);
    }

    void Close()
    {
        opened = null;
        shown = null;
        Content = list;
    }

    // Section is a device's name over its plugins, or over why it shows none;
    // a device that is there with no plugins has no section, and one that is
    // away says so in its heading.
    Control? Section(DevicePlugins device, bool here, bool paused)
    {
        var label = Label(device.Device);
        var heading = new TextBlock { Text = device.Online ? label : Words.Plugins.Away(label), Classes = { "caption" }, FontWeight = FontWeight.SemiBold, Margin = new(4, 0) };
        AutomationProperties.SetHeadingLevel(heading, 2);
        var section = new StackPanel { Spacing = 6, Children = { heading } };
        if (!device.Online)
        {
            return section;
        }
        if (device.Problem != null)
        {
            section.Children.Add(new TextBlock { Text = GoJson.Say(device.Problem), Classes = { "caption", "fail" }, TextWrapping = TextWrapping.Wrap });
        }
        else if (device.Plugins.Length == 0)
        {
            return null;
        }
        else
        {
            var rows = new StackPanel { Spacing = 2 };
            foreach (var plugin in device.Plugins)
            {
                rows.Children.Add(Row(device.Device, here ? null : device.Device, plugin, paused));
            }
            section.Children.Add(new Border { Classes = { "card" }, Padding = new(6), Child = rows });
        }
        return section;
    }

    // A row opens the plugin, with its switch on the right; Go's calls name
    // the device only when it isn't this one.
    Control Row(string device, string? target, Plugin plugin, bool paused)
    {
        var open = new ChoiceRow(plugin.Title, PluginSaid.Summary(plugin, paused), ChoiceMark.None, PluginSaid.Glyph(plugin), online: plugin.On && !paused,
            failed: plugin.Problem != null, tag: plugin.Prompt != null ? Words.Plugins.Thinks : null, ring: plugin.Problem != null);
        open.Click += (_, _) => Open(device, plugin.Name);
        var on = new ToggleSwitch { IsChecked = plugin.On, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 10, 0) };
        AutomationProperties.SetName(on, plugin.Title);
        on.Click += (_, _) => Call("plugin.on", new { device = target, name = plugin.Name, on = on.IsChecked == true });
        var row = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12, Children = { open, on } };
        Grid.SetColumn(on, 1);
        return row;
    }

    // Label is how the Devices page names a device: its own label, else its network name; this computer's is the one it told the network.
    string Label(string device) =>
        node.Peers.FirstOrDefault(peer => peer.Name == device)?.Shown ?? (device == node.Name ? Environment.MachineName : device);

    void OnPause(object? sender, RoutedEventArgs e) => Call("plugins.pause", new { on = pause.IsChecked == true });

    // Call does what the person asked, and says why not; Go's "plugins" event then shows how things are.
    async void Call(string name, object args) => Fail(await Try(name, args));

    async Task<string?> Try(string name, object args)
    {
        if (node.Xenon is not { } xenon)
        {
            return null;
        }
        try
        {
            await xenon.CallAsync<System.Text.Json.JsonElement>(name, args);
            return null;
        }
        catch (InvalidOperationException failure)
        {
            return failure.Message;
        }
    }

    // Fail shows why a call failed, which Go already put in the person's words.
    void Fail(string? message)
    {
        failed.Text = message;
        failed.IsVisible = message != null;
    }
}
