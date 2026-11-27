using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Xenon;

// Notice tells the person something went wrong away from any page, such as
// a screen this computer can't share, in a small window with Close.
static class Notice
{
    public static void Show(string text)
    {
        var notice = new Window
        {
            Title = Words.App.Name,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            Topmost = true,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        var close = new Button { Content = Words.Common.Close, IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => notice.Close();
        notice.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 16,
            MaxWidth = 420,
            Children = { new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, close },
        };
        notice.Show();
    }
}
