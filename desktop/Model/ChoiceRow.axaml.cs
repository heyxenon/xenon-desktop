using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace Xenon;

enum ChoiceMark { None, Chosen }

sealed partial class ChoiceRow : Button
{
    // Keeps Fluent's button look, which is keyed to Button.
    protected override Type StyleKeyOverride => typeof(Button);

    // failed says the line under the name says why it failed; tag is a small label by the name, and ring marks the badge as needing a fix.
    public ChoiceRow(string title, string? detail, ChoiceMark mark, Geometry? device = null, bool online = true, bool failed = false, string? tag = null, bool ring = false)
    {
        InitializeComponent();
        this.title.Text = title;
        this.detail.Text = detail;
        this.detail.IsVisible = detail != null;
        this.detail.Classes.Set("fail", failed);
        badge.IsVisible = device != null;
        badge.Classes.Set("online", online);
        badge.Classes.Set("fail", ring);
        this.tag.IsVisible = tag != null;
        tagText.Text = tag;
        icon.Data = device;
        check.IsVisible = mark == ChoiceMark.Chosen;
        AutomationProperties.SetName(this, detail == null ? title : $"{title}, {detail}");
    }

    // Lead puts a plain icon, such as a key, where a device's badge goes.
    public ChoiceRow Lead(string iconName)
    {
        lead.Data = Icon(iconName);
        lead.IsVisible = true;
        return this;
    }

    // AddAction puts a button at the row's end, such as Watch on a device.
    public void AddAction(string name, Action clicked)
    {
        if (trailing.Content is not StackPanel actions)
        {
            actions = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };
            Trailing(actions);
        }
        var button = new Button { Content = name, Classes = { "text" } };
        button.Bind(ForegroundProperty, button.GetResourceObservable("Link"));
        button.Click += (_, e) =>
        {
            e.Handled = true; // the button's, not the row's
            clicked();
        };
        actions.Children.Add(button);
    }

    // Trailing puts a control, such as Start or a download button, at the row's end.
    public ChoiceRow Trailing(Control control)
    {
        trailing.Content = control;
        return this;
    }

    // ShowProgress shows a bar at percent, and words under it.
    public void ShowProgress(int percent, string words)
    {
        progress.Value = percent;
        progress.IsVisible = true;
        detail.Text = words;
        detail.IsVisible = true;
    }

    // ShowAction names what clicking the row does, at its end, as rows don't
    // light up under the pointer.
    public void ShowAction(string name)
    {
        var words = new TextBlock { Text = name, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        words.Bind(TextBlock.ForegroundProperty, words.GetResourceObservable("Link"));
        Trailing(words);
        AutomationProperties.SetHelpText(this, name);
    }

    // AddTo puts row at the end of a card's rows, under a thin line after the first.
    public static void AddTo(Panel rows, Control row)
    {
        if (rows.Children.Count > 0)
        {
            var line = new Rectangle { Height = 1, Margin = new Thickness(10, 0) };
            line.Bind(Shape.FillProperty, line.GetResourceObservable("Rule"));
            rows.Children.Add(line);
        }
        rows.Children.Add(row);
    }

    // Icon is the icon named, such as "IconKey".
    public static Geometry? Icon(string name) => Application.Current?.FindResource(name) as Geometry;

    // IconButton is a small button showing only an icon, named for screen readers.
    public static Button IconButton(string iconName, string name)
    {
        var button = new Button { Classes = { "icon" }, Content = new PathIcon { Data = Icon(iconName), Width = 16, Height = 16 } };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        return button;
    }

    // Chevron says the row opens a page.
    public static PathIcon Chevron()
    {
        var chevron = new PathIcon { Data = Icon("IconChevronRight"), Width = 12, Height = 12 };
        chevron.Bind(ForegroundProperty, chevron.GetResourceObservable("Quiet"));
        return chevron;
    }
}
