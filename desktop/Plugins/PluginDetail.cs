using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Xenon;

// PluginDetail is one plugin: what it does and when it runs, a way to fix it
// when its last run failed, its switch and last runs, and Run now, Change and Remove.
sealed class PluginDetail : UserControl
{
    const int RunsPage = 10;

    readonly Plugin plugin;
    readonly string? target; // the device it is on, null for this one, as Go's calls take it
    readonly Node node;
    readonly Func<string, object, Task<string?>> attempt;
    readonly StackPanel runs = new() { Spacing = 2 };
    readonly TextBlock failed = new() { Classes = { "caption", "fail" }, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    PluginRun[] ran = [];
    int shown = RunsPage;

    public PluginDetail(Plugin plugin, string? target, bool paused, string device, Node node, Action back,
        Func<string, object, Task<string?>> attempt, Action<string> draftChat, Action seeChats)
    {
        this.plugin = plugin;
        this.target = target;
        this.node = node;
        this.attempt = attempt;
        var page = new StackPanel { MaxWidth = 640, Margin = new(24), Spacing = 24 };
        page.Children.Add(Back(back));
        page.Children.Add(Header(paused, device));
        if (plugin.Problem != null)
        {
            page.Children.Add(Fix(draftChat));
        }
        page.Children.Add(Switch());
        page.Children.Add(Facts());
        page.Children.Add(Runs());
        if (plugin.Prompt != null)
        {
            page.Children.Add(Button(Words.Plugins.SeeChats, seeChats));
        }
        page.Children.Add(Actions(back, draftChat));
        page.Children.Add(failed);
        Content = new ScrollViewer { Content = page };
        _ = LoadRuns();
    }

    static Button Back(Action back)
    {
        var button = new Button { Classes = { "text" }, HorizontalAlignment = HorizontalAlignment.Left, Content = new PathIcon { Data = PluginSaid.Icon("IconBack"), Width = 16, Height = 16 } };
        AutomationProperties.SetName(button, Words.Plugins.Title);
        button.Click += (_, _) => back();
        return button;
    }

    static Button Button(string text, Action click, bool danger = false)
    {
        var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left };
        button.Classes.Set("danger", danger);
        button.Click += (_, _) => click();
        return button;
    }

    // Its glyph, name and what it does, and whether Pause all holds it or it is on another device.
    Control Header(bool paused, string device)
    {
        var badge = new Border { Classes = { "badge" }, Child = new PathIcon { Data = PluginSaid.Glyph(plugin) } };
        badge.Classes.Set("online", plugin.On && !paused);
        badge.Classes.Set("fail", plugin.Problem != null);
        var where = new[] { paused ? Words.Plugins.Paused : "", target == null ? "" : Words.Plugins.OnDevice(device) }.Where(part => part != "");
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = plugin.Title, Classes = { "title" }, TextWrapping = TextWrapping.Wrap });
        text.Children.Add(Caption(string.Join(" · ", where.Append(plugin.Prompt != null ? Words.Plugins.Thinks : Words.Plugins.RunsCode))));
        text.Children.Add(new TextBlock { Text = plugin.About, TextWrapping = TextWrapping.Wrap });
        var header = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 12, Children = { badge, text } };
        Grid.SetColumn(text, 1);
        return header;
    }

    // Why the last run failed, and a new chat about it, drafted for the person to send.
    Control Fix(Action<string> draftChat)
    {
        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(new TextBlock { Text = Words.Plugins.Failed(GoJson.Say(plugin.Problem!)), Classes = { "fail" }, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(Button(Words.Plugins.FixInChat, () => draftChat(Words.Plugins.FixAsk(plugin.Title))));
        return new Border { Classes = { "card" }, Child = body };
    }

    Control Switch()
    {
        var on = new ToggleSwitch { IsChecked = plugin.On, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(on, Words.Plugins.On);
        on.Click += async (_, _) => Fail(await attempt("plugin.on", new { device = target, name = plugin.Name, on = on.IsChecked == true }));
        var row = new Grid { ColumnDefinitions = new("*,Auto"), Children = { new TextBlock { Text = Words.Plugins.On, VerticalAlignment = VerticalAlignment.Center }, on } };
        Grid.SetColumn(on, 1);
        return new Border { Classes = { "card" }, Child = row };
    }

    // When it last ran and runs next, what sets it off, and its prompt or tools.
    Control Facts()
    {
        var facts = new StackPanel { Spacing = 4 };
        facts.Children.Add(Caption(plugin.Ran is { } last ? Words.Plugins.Ran(PluginSaid.When(last)) : Words.Plugins.NeverRan));
        if (plugin.Next is { } next)
        {
            facts.Children.Add(Caption(Words.Plugins.Next(PluginSaid.When(next))));
        }
        foreach (var trigger in plugin.When)
        {
            facts.Children.Add(Caption(PluginSaid.Trigger(trigger)));
        }
        facts.Children.Add(Caption(plugin.Prompt is { } prompt ? $"“{prompt}”" : Words.Plugins.Uses(PluginSaid.ToolNames(plugin.Tools ?? []))));
        return new Border { Classes = { "card" }, Child = facts };
    }

    Control Runs()
    {
        var card = new StackPanel { Spacing = 6 };
        var heading = new TextBlock { Text = Words.Plugins.Runs, Classes = { "caption" }, FontWeight = FontWeight.SemiBold };
        AutomationProperties.SetHeadingLevel(heading, 2);
        card.Children.Add(heading);
        card.Children.Add(runs);
        return new Border { Classes = { "card" }, Child = card };
    }

    async Task LoadRuns()
    {
        if (node.Xenon is not { } xenon)
        {
            return;
        }
        try
        {
            ran = await Task.Run(() => xenon.Call<PluginRun[]>("plugin.runs", new { device = target, name = plugin.Name }));
            ShowRuns();
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
        }
    }

    // ShowRuns lists the newest runs, and Older runs shows ten more.
    void ShowRuns()
    {
        runs.Children.Clear();
        if (ran.Length == 0)
        {
            runs.Children.Add(Caption(Words.Plugins.NeverRan));
        }
        foreach (var run in ran.Take(shown))
        {
            runs.Children.Add(Caption(PluginSaid.RunLine(run)));
        }
        if (ran.Length > shown)
        {
            runs.Children.Add(Button(Words.Plugins.OlderRuns, () =>
            {
                shown += RunsPage;
                ShowRuns();
            }));
        }
    }

    Control Actions(Action back, Action<string> draftChat)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(Button(Words.Plugins.RunNow, async () => Fail(await attempt("plugin.run", new { device = target, name = plugin.Name }))));
        row.Children.Add(Button(Words.Plugins.Change, () => draftChat(Words.Plugins.ChangeAsk(plugin.Title))));
        row.Children.Add(Button(Words.Common.Remove, async () =>
        {
            if (TopLevel.GetTopLevel(this) is Window owner && await Dialog.Ask(owner, Words.Plugins.RemoveAsk(plugin.Title), Words.Plugins.RemoveText, Words.Common.Remove))
            {
                var why = await attempt("plugin.remove", new { device = target, name = plugin.Name });
                Fail(why);
                if (why == null)
                {
                    back();
                }
            }
        }, danger: true));
        return row;
    }

    void Fail(string? message)
    {
        failed.Text = message;
        failed.IsVisible = message != null;
    }

    static TextBlock Caption(string text) => new() { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
}
