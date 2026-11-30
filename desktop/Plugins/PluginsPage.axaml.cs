using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Xenon;

sealed partial class PluginsPage : UserControl
{
    readonly Node node;

    public PluginsPage(Node node)
    {
        InitializeComponent();
        this.node = node;
        Show();
        node.Changed += Show;
        DetachedFromVisualTree += (_, _) => node.Changed -= Show;
        _ = node.ListPlugins();
    }

    void Show()
    {
        rows.Children.Clear();
        foreach (var plugin in node.Plugins)
        {
            rows.Children.Add(Row(plugin));
        }
        none.IsVisible = node.Plugins.Length == 0;
        card.IsVisible = !none.IsVisible;
    }

    // Its title, what it does, how and when it runs, what it thinks about or
    // uses, when it last ran and why that failed, with its switch on the right.
    Control Row(Plugin plugin)
    {
        var about = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        about.Children.Add(new TextBlock { Text = plugin.Title, FontWeight = FontWeight.SemiBold });
        about.Children.Add(Caption(plugin.About));
        var how = plugin.Prompt != null ? Words.Plugins.Thinks : Words.Plugins.RunsCode;
        about.Children.Add(Caption(string.Join(" · ", plugin.When.Select(Trigger).Prepend(how))));
        var does = plugin.Prompt is { } prompt ? $"“{prompt}”" : Words.Plugins.Uses(string.Join(", ", (plugin.Tools ?? []).Select(Lines.ToolName)));
        about.Children.Add(Caption(does));
        about.Children.Add(Caption(plugin.Ran is { } ran ? Words.Plugins.Ran(ran.ToLocalTime().ToString("g")) : Words.Plugins.NeverRan));
        if (plugin.Problem != null)
        {
            var problem = Caption(Words.Plugins.Failed(GoJson.Say(plugin.Problem)));
            problem.Classes.Add("fail");
            about.Children.Add(problem);
        }
        var on = new ToggleSwitch { IsChecked = plugin.On, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(on, plugin.Title);
        on.IsCheckedChanged += (_, _) => Call("plugin.on", new { name = plugin.Name, on = on.IsChecked == true });
        var run = new MenuItem { Header = Words.Plugins.RunNow };
        run.Click += (_, _) => Call("plugin.run", new { name = plugin.Name });
        var remove = new MenuItem { Header = Words.Common.Remove };
        remove.Click += (_, _) => Call("plugin.remove", new { name = plugin.Name });
        var row = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12, Margin = new(10, 6), Background = Brushes.Transparent };
        row.Children.Add(about);
        row.Children.Add(on);
        Grid.SetColumn(on, 1);
        row.ContextMenu = new ContextMenu { Items = { run, remove } };
        return row;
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
        _ => Words.Plugins.OnRun,
    };

    static TextBlock Caption(string text) => new() { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };

    // Go's "plugins" event shows what changed.
    async void Call(string name, object args)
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
            failed.Text = GoJson.Say(failure.Message);
            failed.IsVisible = true;
        }
    }
}
