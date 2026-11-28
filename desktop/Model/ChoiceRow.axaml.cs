using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace Xenon;

enum ChoiceMark { None, Chosen, Loading }

sealed partial class ChoiceRow : Button
{
    // Keeps Fluent's button look, which is keyed to Button.
    protected override Type StyleKeyOverride => typeof(Button);

    // failed says the line under the name says why it failed.
    public ChoiceRow(string title, string? detail, ChoiceMark mark, Geometry? icon = null, bool online = true, bool failed = false)
    {
        InitializeComponent();
        this.title.Text = title;
        this.detail.Text = detail;
        this.detail.IsVisible = detail != null;
        this.detail.Classes.Set("fail", failed);
        badge.IsVisible = icon != null;
        badge.Classes.Set("online", online);
        this.icon.Data = icon;
        check.IsVisible = mark == ChoiceMark.Chosen;
        spinner.IsVisible = mark == ChoiceMark.Loading;
        AutomationProperties.SetName(this, detail == null ? title : $"{title}, {detail}");
    }
}
