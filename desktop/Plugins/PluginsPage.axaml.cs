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

    // Its title, what it does, what it uses and why its last run failed,
    // with its switch on the right.
    Control Row(Plugin plugin)
    {
        var about = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        about.Children.Add(new TextBlock { Text = plugin.Title, FontWeight = FontWeight.SemiBold });
        about.Children.Add(Caption(plugin.About));
        about.Children.Add(Caption(Words.Plugins.Uses(string.Join(", ", plugin.Tools.Select(Lines.ToolName)))));
        if (plugin.Problem != null)
        {
            var problem = Caption(Words.Plugins.Failed(plugin.Problem));
            problem.Classes.Add("fail");
            about.Children.Add(problem);
        }
        var on = new ToggleSwitch { IsChecked = plugin.On, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(on, plugin.Title);
        on.IsCheckedChanged += (_, _) => Call("plugin.on", new { name = plugin.Name, on = on.IsChecked == true });
        var remove = new MenuItem { Header = Words.Common.Remove };
        remove.Click += (_, _) => Call("plugin.remove", new { name = plugin.Name });
        var row = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12, Margin = new(10, 6), Background = Brushes.Transparent };
        row.Children.Add(about);
        row.Children.Add(on);
        Grid.SetColumn(on, 1);
        row.ContextMenu = new ContextMenu { Items = { remove } };
        return row;
    }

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
