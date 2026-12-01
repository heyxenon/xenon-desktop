using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Xenon;

// Dialog is xenon's small window: a heading, what it's about, and its buttons on the right.
sealed class Dialog : Window
{
    public Dialog(string? heading, Control? about, params Button[] buttons)
    {
        Title = Words.App.Name;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var column = new StackPanel { Margin = new Thickness(24), Spacing = 16, MaxWidth = 400 };
        if (heading != null)
        {
            column.Children.Add(new TextBlock { Text = heading, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        row.Children.AddRange(buttons);
        if (about != null)
        {
            column.Children.Add(about);
        }
        column.Children.Add(row);
        Content = column;
    }

    public static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    // Cancel has the focus, so Enter or Esc never confirms by accident; stop closes it unanswered.
    public static async Task<bool> Ask(Window owner, string question, string? detail, string yes, CancellationToken stop = default)
    {
        var cancel = new Button { Content = Words.Common.Cancel, IsCancel = true };
        var go = new Button { Content = yes, Classes = { "danger" } };
        var dialog = new Dialog(question, detail == null ? null : Text(detail), cancel, go);
        cancel.Click += (_, _) => dialog.Close(false);
        go.Click += (_, _) => dialog.Close(true);
        dialog.Opened += (_, _) => cancel.Focus();
        using var unasked = stop.Register(() => Dispatcher.UIThread.Post(() => dialog.Close(false)));
        return await dialog.ShowDialog<bool>(owner);
    }

    // Tell says something went wrong away from any page, such as a screen this computer can't share.
    public static void Tell(string text)
    {
        var close = new Button { Content = Words.Common.Close, IsDefault = true, IsCancel = true };
        var dialog = new Dialog(null, Text(text), close)
        {
            Topmost = true,
            ShowInTaskbar = true,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        close.Click += (_, _) => dialog.Close();
        dialog.Show();
    }
}
