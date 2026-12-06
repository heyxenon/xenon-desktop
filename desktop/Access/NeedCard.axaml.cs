using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Xenon;

// NeedCard shows Go's card while a tool waits: Allow opens what grants the
// access, and Go goes on once it is granted; Not now refuses it.
sealed partial class NeedCard : UserControl
{
    readonly Node node;

    public NeedCard(Node node)
    {
        InitializeComponent();
        this.node = node;
        AttachedToVisualTree += (_, _) =>
        {
            node.Changed += Show;
            Show();
        };
        DetachedFromVisualTree += (_, _) => node.Changed -= Show;
    }

    void Show()
    {
        IsVisible = node.Need?.Id != null;
        title.Text = Access.Named(node.Need?.Access)?.Title ?? Words.Access.Needs;
    }

    async void OnAllow(object? sender, RoutedEventArgs e)
    {
        var access = Access.Named(node.Need?.Access);
        await Answer(true);
        if (access != null)
        {
            await access.Ask();
        }
    }

    async void OnNotNow(object? sender, RoutedEventArgs e) => await Answer(false);

    // Go refuses an answer to a card already gone, and its next event hides it, so the refusal is dropped.
    async Task Answer(bool allow)
    {
        if (node.Xenon is { } xenon && node.Need?.Id is { } id)
        {
            await xenon.CallAsync("need.answer", new { id, allow });
        }
    }
}
