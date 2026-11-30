using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Xenon;

// NoticeWindows shows a notice in xenon's own small window, stacked up from
// the bottom-right corner of the main screen, until it is answered or a
// while passes, as a notification would.
static class NoticeWindows
{
    // Gap is the space between notices, and around them, in device-independent pixels.
    const int Gap = 12;

    static readonly TimeSpan shownFor = TimeSpan.FromSeconds(30);

    static readonly List<Window> shown = [];

    public static void Show(Node node, Notice notice)
    {
        var box = notice.Reply != null ? new TextBox { PlaceholderText = GoJson.Say(notice.Reply) } : null;
        var labels = notice.Buttons ?? [];
        var buttons = labels.Select(label => new Button { Content = GoJson.Say(label) }).ToList();
        var reply = box != null ? new Button { Content = Words.Plugins.Reply, IsDefault = true } : null;
        var window = new Dialog(notice.Title.Length > 0 ? GoJson.Say(notice.Title) : null, Body(GoJson.Say(notice.Text), box), [.. buttons, .. Optional(reply)])
        {
            Topmost = true,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
        };
        // Go knows a button by its label as it sent it, which may be a word as JSON.
        foreach (var (button, label) in buttons.Zip(labels))
        {
            button.Click += (_, _) => Answer(node, notice, window, label, null);
        }
        if (reply != null)
        {
            reply.Click += (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(box!.Text))
                {
                    Answer(node, notice, window, null, box.Text);
                }
            };
        }
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                window.Close();
            }
        };
        // The first size is a window's default, before it fits its content, so each size restacks.
        window.SizeChanged += (_, _) => Stack();
        window.Closed += (_, _) =>
        {
            shown.Remove(window);
            Stack();
        };
        shown.Add(window);
        window.Show();
        // One the person is in, maybe typing a reply, stays until they leave it.
        DispatcherTimer.RunOnce(() =>
        {
            if (!window.IsActive)
            {
                window.Close();
            }
        }, shownFor);
    }

    static Button[] Optional(Button? button) => button != null ? [button] : [];

    // Body is the text, if any, and under it the reply box when the notice takes a reply.
    static Control? Body(string text, TextBox? box)
    {
        var body = new StackPanel { Spacing = 8 };
        if (text.Length > 0)
        {
            body.Children.Add(Dialog.Text(text));
        }
        if (box != null)
        {
            body.Children.Add(box);
        }
        return body.Children.Count > 0 ? body : null;
    }

    static void Answer(Node node, Notice notice, Window window, string? button, string? text)
    {
        window.Close();
        notice.Answer(node, button, text);
    }

    // Stack puts the oldest notice in the corner and each newer one above it.
    static void Stack()
    {
        // Xvfb and some X servers name no primary screen.
        if (shown.FirstOrDefault()?.Screens is not { } screens || (screens.Primary ?? screens.All.FirstOrDefault()) is not { } screen)
        {
            return;
        }
        var area = screen.WorkingArea;
        var gap = (int)(Gap * screen.Scaling);
        var bottom = area.Bottom;
        foreach (var window in shown)
        {
            var size = PixelSize.FromSize(window.FrameSize ?? window.ClientSize, screen.Scaling);
            bottom -= gap + size.Height;
            window.Position = new PixelPoint(area.Right - gap - size.Width, bottom);
        }
    }
}
