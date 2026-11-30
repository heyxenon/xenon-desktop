using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Xenon;

sealed partial class PluginsPage : UserControl
{
    readonly Node node;

    // The rows the person opened, by device and plugin, kept open as the page refreshes.
    readonly HashSet<(string Device, string Name)> opened = [];

    public PluginsPage(Node node)
    {
        InitializeComponent();
        this.node = node;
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
            Show(await Task.Run(() => xenon.Call<Everywhere>("plugins.everywhere", new { })));
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
        }
    }

    void Show(Everywhere everywhere)
    {
        pause.IsChecked = everywhere.Paused;
        devices.Children.Clear();
        for (var i = 0; i < everywhere.Devices.Length; i++)
        {
            if (Section(everywhere.Devices[i], here: i == 0, everywhere.Paused) is { } section)
            {
                devices.Children.Add(section);
            }
        }
        none.IsVisible = everywhere.Devices.All(device => device.Plugins.Length == 0);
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
            section.Children.Add(Problem(GoJson.Say(device.Problem)));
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
                rows.Children.Add(Row(device.Device, here, plugin, paused));
            }
            section.Children.Add(new Border { Classes = { "card" }, Padding = new(6), Child = rows });
        }
        return section;
    }

    // A row opens to show the plugin's last runs, with its switch on the
    // right; Go's calls name the device only when it isn't this one.
    Control Row(string device, bool here, Plugin plugin, bool paused)
    {
        var target = here ? null : device;
        var key = (device, plugin.Name);
        var runs = new StackPanel { Spacing = 2, Margin = new(10, 0, 10, 6), IsVisible = false };
        var open = new Button { Classes = { "row" }, Content = About(plugin, Where(paused, target == null ? null : Label(target))) };
        AutomationProperties.SetName(open, plugin.Title);
        open.Click += (_, _) =>
        {
            runs.IsVisible = !runs.IsVisible;
            if (runs.IsVisible)
            {
                opened.Add(key);
                ShowRuns(runs, target, plugin.Name);
            }
            else
            {
                opened.Remove(key);
            }
        };
        var on = new ToggleSwitch { IsChecked = plugin.On, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 10, 0) };
        AutomationProperties.SetName(on, plugin.Title);
        on.Click += (_, _) => Call("plugin.on", new { device = target, name = plugin.Name, on = on.IsChecked == true }, target);
        var run = new MenuItem { Header = Words.Plugins.RunNow };
        run.Click += (_, _) => Call("plugin.run", new { device = target, name = plugin.Name }, target);
        var remove = new MenuItem { Header = Words.Common.Remove };
        remove.Click += (_, _) => Call("plugin.remove", new { device = target, name = plugin.Name }, target);
        var row = new Grid { ColumnDefinitions = new("*,Auto"), RowDefinitions = new("Auto,Auto"), ColumnSpacing = 12 };
        row.Children.Add(open);
        row.Children.Add(on);
        row.Children.Add(runs);
        Grid.SetColumn(on, 1);
        Grid.SetRow(runs, 1);
        Grid.SetColumnSpan(runs, 2);
        row.ContextMenu = new ContextMenu { Items = { run, remove } };
        if (opened.Contains(key))
        {
            runs.IsVisible = true;
            ShowRuns(runs, target, plugin.Name);
        }
        return row;
    }

    // Its title; whether Pause all holds it, where it is, whether it thinks or
    // runs code and what sets it off; what it does, what it thinks about or
    // uses, when it last ran and why that failed.
    static StackPanel About(Plugin plugin, IEnumerable<string> where)
    {
        var about = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        about.Children.Add(new TextBlock { Text = plugin.Title, FontWeight = FontWeight.SemiBold });
        var how = plugin.Prompt != null ? Words.Plugins.Thinks : Words.Plugins.RunsCode;
        about.Children.Add(Caption(string.Join(" · ", where.Append(how).Concat(plugin.When.Select(Trigger)))));
        about.Children.Add(Caption(plugin.About));
        var does = plugin.Prompt is { } prompt ? $"“{prompt}”" : Words.Plugins.Uses(ToolNames(plugin.Tools ?? []));
        about.Children.Add(Caption(does));
        about.Children.Add(Caption(plugin.Ran is { } ran ? Words.Plugins.Ran(When(ran)) : Words.Plugins.NeverRan));
        if (plugin.Problem != null)
        {
            about.Children.Add(Problem(Words.Plugins.Failed(GoJson.Say(plugin.Problem))));
        }
        return about;
    }

    // Where says that Pause all holds the plugin, and which device it is on when it isn't this one.
    static IEnumerable<string> Where(bool paused, string? device)
    {
        if (paused)
        {
            yield return Words.Plugins.Paused;
        }
        if (device != null)
        {
            yield return Words.Plugins.OnDevice(device);
        }
    }

    // ShowRuns fills an opened row with the plugin's last runs, newest first.
    async void ShowRuns(StackPanel runs, string? device, string name)
    {
        runs.Children.Clear();
        runs.Children.Add(new TextBlock { Text = Words.Plugins.Runs, Classes = { "caption" }, FontWeight = FontWeight.SemiBold });
        if (node.Xenon is not { } xenon)
        {
            return;
        }
        try
        {
            var ran = await Task.Run(() => xenon.Call<PluginRun[]>("plugin.runs", new { device, name }));
            if (ran.Length == 0)
            {
                runs.Children.Add(Caption(Words.Plugins.NeverRan));
            }
            foreach (var run in ran)
            {
                runs.Children.Add(Caption(RunLine(run)));
            }
        }
        catch (InvalidOperationException failure)
        {
            runs.Children.Add(Problem(failure.Message));
        }
    }

    // RunLine is how a run ended and when, why it didn't run as it should, and the tools it used.
    static string RunLine(PluginRun run)
    {
        var when = When(run.At);
        List<string> parts = [run.Outcome switch
        {
            "ran" => Words.Plugins.RunRan(when),
            "late" => Words.Plugins.RunLate(when),
            "skipped" => Words.Plugins.RunSkipped(when),
            "failed" => Words.Plugins.RunFailed(when),
            "refused" => Words.Plugins.RunRefused(when),
            _ => Words.Plugins.RunRan(when), // an outcome newer than this app
        }];
        if (run.Why != null)
        {
            parts.Add(GoJson.Say(run.Why));
        }
        if (run.Tools is { Length: > 0 } tools)
        {
            parts.Add(Words.Plugins.Uses(ToolNames(tools)));
        }
        return string.Join(" · ", parts);
    }

    // Trigger says what one of a plugin's triggers waits for.
    static string Trigger(When trigger) => trigger.At != null ? Words.Plugins.OnTime : trigger.On switch
    {
        "notice" => Words.Plugins.OnNotice,
        "notice_removed" => Words.Plugins.OnNoticeRemoved,
        "reply" => Words.Plugins.OnReply,
        "power" => Words.Plugins.OnPower,
        "screen" => Words.Plugins.OnScreen,
        "place" => Words.Plugins.OnPlace,
        "bluetooth" => Words.Plugins.OnBluetooth,
        "focus" => Words.Plugins.OnFocus,
        "signal" => Words.Plugins.OnSignal,
        "presence" => Words.Plugins.OnPresence,
        "motion" => Words.Plugins.OnMotion,
        _ => Words.Plugins.OnRun,
    };

    // Label is how the Devices page names a device: its own label, else its network name.
    string Label(string device) => node.Peers.FirstOrDefault(peer => peer.Name == device)?.Shown ?? device;

    static string When(DateTimeOffset at) => at.ToLocalTime().ToString("g");

    static string ToolNames(string[] tools) => string.Join(", ", tools.Select(Lines.ToolName));

    static TextBlock Caption(string text) => new() { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };

    static TextBlock Problem(string text) => new() { Text = text, Classes = { "caption", "fail" }, TextWrapping = TextWrapping.Wrap };

    void OnPause(object? sender, RoutedEventArgs e) => Call("plugins.pause", new { on = pause.IsChecked == true });

    // Call does what the person asked. Go's "plugins" event then shows a
    // change on this device; one on another device, or a failure, which puts
    // a switch back, needs listing again.
    async void Call(string name, object args, string? device = null)
    {
        if (node.Xenon is not { } xenon)
        {
            return;
        }
        failed.IsVisible = false;
        try
        {
            await Task.Run(() => xenon.Call<System.Text.Json.JsonElement>(name, args));
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
            Load();
            return;
        }
        if (device != null)
        {
            Load();
        }
    }

    // Fail shows why a call failed, which Go already put in the person's words.
    void Fail(string message)
    {
        failed.Text = message;
        failed.IsVisible = true;
    }
}
