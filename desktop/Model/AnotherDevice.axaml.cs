using Avalonia.Controls;

namespace Xenon;

sealed partial class AnotherDevice : UserControl
{
    readonly Node node;

    public AnotherDevice(Node node)
    {
        InitializeComponent();
        this.node = node;
        Show();
        node.Changed += Show;
        DetachedFromVisualTree += (_, _) => node.Changed -= Show;
    }

    void Show()
    {
        var shown = Devices();
        devices.Children.Clear();
        foreach (var peer in shown)
        {
            ChoiceRow.AddTo(devices, Row(peer));
        }
        devicesCard.IsVisible = shown.Length > 0;
        alone.IsVisible = shown.Length == 0;
    }

    // Every device running xenon online, those that answer first, and the
    // one thought on even while it's offline.
    Peer[] Devices() => node.Peers
        .Where(peer => peer.Online && peer.State != null || peer.Name == node.Model?.ThinkOn)
        .OrderBy(peer => string.IsNullOrEmpty(peer.State?.Model))
        .ToArray();

    ChoiceRow Row(Peer peer)
    {
        var model = peer.State?.Model;
        var answers = !string.IsNullOrEmpty(model);
        var detail = !peer.Online ? Words.Devices.StatusOffline : answers ? node.ModelName(model!) : Words.Model.None;
        var mark = peer.Name == node.Model?.ThinkOn ? ChoiceMark.Chosen : ChoiceMark.None;
        var row = new ChoiceRow(peer.Shown, detail, mark, DevicesPage.Icon(peer.State?.Kind ?? "", peer.OS), peer.Online)
        {
            IsEnabled = peer.Online && answers,
        };
        row.Click += (_, _) => Use(peer);
        return row;
    }

    // Thinking on another device keeps this one's own model for later.
    async void Use(Peer peer)
    {
        failed.IsVisible = false;
        try
        {
            await node.UseModel(new Choice(node.Model?.Provider, node.Model?.Name, ThinkOn: peer.Name));
        }
        catch (InvalidOperationException failure)
        {
            failed.Text = failure.Message;
            failed.IsVisible = true;
        }
    }
}
