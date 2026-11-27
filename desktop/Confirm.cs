using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Xenon;

// Cancel has the focus, so Enter or Esc never confirms by accident.
static class Confirm
{
    public static Task<bool> Ask(Window owner, string question, string detail, string yes)
    {
        var dialog = new Window
        {
            Title = Words.App.Name,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var cancel = new Button { Content = Words.Common.Cancel, IsCancel = true };
        var go = new Button { Content = yes, Classes = { "danger" } };
        cancel.Click += (_, _) => dialog.Close(false);
        go.Click += (_, _) => dialog.Close(true);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 16,
            MaxWidth = 380,
            Children =
            {
                new TextBlock { Text = question, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, go } },
            },
        };
        dialog.Opened += (_, _) => cancel.Focus();
        return dialog.ShowDialog<bool>(owner);
    }
}
