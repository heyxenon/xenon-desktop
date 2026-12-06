using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Xenon;

sealed partial class DevicesPage : UserControl
{
    readonly Node node;
    readonly Screens screens;

    public DevicesPage(Node node, Screens screens)
    {
        InitializeComponent();
        this.node = node;
        this.screens = screens;
        Update();
        screens.Changed += Update;
        DetachedFromVisualTree += (_, _) => screens.Changed -= Update;
    }

    public void Update()
    {
        thisDevice.Text = Words.Devices.This(Node.Label);
        thisIcon.Data = Icon(Node.Kind, "");
        devices.Children.Clear();
        foreach (var peer in node.Peers)
        {
            devices.Children.Add(Row(peer));
        }
        alone.IsVisible = node.Peers.Length == 0;
        showing.IsVisible = screens.Watchers.Length > 0;
        showingText.Text = Words.Share.ShowingComputer(string.Join(", ", screens.Watchers));
    }

    // A device online that shows its screen can be watched here, and
    // controlled too when something can press on it. Any device can be
    // removed, online or not, such as a lost phone.
    ChoiceRow Row(Peer peer)
    {
        var status = peer.Online ? Words.Devices.StatusOnline : Words.Devices.StatusOffline;
        var row = new ChoiceRow(peer.Shown, status, ChoiceMark.None, Icon(peer.State?.Kind ?? "", peer.OS), peer.Online);
        if (peer.Online && peer.ShowsScreen)
        {
            row.AddAction(Words.Control.Watch, () => _ = screens.Watch(peer.Name));
            if (node.CanPress(peer.Name))
            {
                row.AddAction(Words.Control.Take, () => Control(peer.Name));
            }
        }
        row.AddAction(Words.Common.Remove, () => _ = Remove(peer));
        return row;
    }

    void Control(string device)
    {
        WatchWindow.ControlNext(device);
        _ = screens.Watch(device);
    }

    async Task Remove(Peer peer)
    {
        if (node.Xenon is not { } xenon || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }
        if (!await Dialog.Ask(owner, Words.Devices.RemoveAsk(peer.Shown), Words.Devices.RemoveAbout, Words.Common.Remove))
        {
            return;
        }
        try
        {
            await xenon.CallAsync<JsonElement>("devices.remove", new { device = peer.Name });
        }
        catch (InvalidOperationException failure)
        {
            Dialog.Tell(failure.Message);
        }
    }

    // Falls back to the device's system when it didn't say its kind.
    public static Geometry? Icon(string kind, string os)
    {
        var key = kind switch
        {
            "phone" => "IconPhone",
            "tablet" => "IconTablet",
            "watch" => "IconWatch",
            "tv" => "IconTv",
            "laptop" => "IconLaptop",
            "desktop" => "IconDesktop",
            "server" => "IconServer",
            _ => os switch
            {
                "macOS" => "IconLaptop",
                "iOS" or "android" => "IconPhone",
                "windows" or "linux" => "IconDesktop",
                _ => "IconDevices",
            },
        };
        return Application.Current?.FindResource(key) as Geometry;
    }

    // The only device loses its chats for good, so the question says so.
    void OnLeave(object? sender, RoutedEventArgs e) => Safe.Run(AskLeave);

    async Task AskLeave()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }
        var alone = node.Peers.Length == 0;
        if (await Dialog.Ask(owner, Words.Leave.Ask, alone ? Words.Leave.Alone : Words.Leave.Kept, Words.Common.Leave))
        {
            await Leave(owner, anyway: alone);
        }
    }

    // If the other devices couldn't copy the chats, it offers to leave anyway.
    async Task Leave(Window owner, bool anyway)
    {
        if (node.Xenon is not { } xenon)
        {
            return;
        }
        leave.IsEnabled = false;
        leaveText.Text = Words.Leave.Leaving;
        try
        {
            // Go then says "removed", which starts xenon again to sign in.
            await xenon.CallAsync<JsonElement>("leave", new { anyway });
            return;
        }
        catch (InvalidOperationException failure)
        {
            leave.IsEnabled = true;
            leaveText.Text = Words.Leave.Network;
            if (await Dialog.Ask(owner, Words.Leave.Couldnt, Words.Leave.CouldntWhy(failure.Message), Words.Leave.Anyway))
            {
                await Leave(owner, anyway: true);
            }
        }
    }

    void OnAddDevice(object? sender, RoutedEventArgs e)
    {
        if (node.Xenon is { } xenon && TopLevel.GetTopLevel(this) is Window owner)
        {
            AddDevice.Ask(owner, xenon);
        }
    }

    void OnStopShowing(object? sender, RoutedEventArgs e) => _ = screens.StopShowing();
}
