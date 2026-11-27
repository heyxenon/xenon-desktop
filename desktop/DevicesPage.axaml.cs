using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Xenon;

// Sharing says the device's screen can be watched now; SharingOff that it is
// online but has screen sharing off.
record DeviceRow(string Name, bool Online, Geometry? Icon, string Status, bool Sharing = false, bool SharingOff = false)
{
    public string Spoken => $"{Name}, {Status}";
}

sealed partial class DevicesPage : UserControl
{
    readonly Node node;

    public DevicesPage(Node node)
    {
        InitializeComponent();
        this.node = node;
        Update();
    }

    public void Update()
    {
        thisDevice.Text = Words.Devices.This(node.Name ?? "");
        thisIcon.Data = Icon(Node.Kind, "");
        DeviceRow[] here = [new(node.Name ?? "", true, Icon(Node.Kind, ""), Words.Devices.ThisComputer)];
        devices.ItemsSource = here.Concat(node.Peers.Select(Row)).ToArray();
    }

    static DeviceRow Row(Peer peer)
    {
        var sharing = peer.Online && peer.State?.Sharing == true;
        return new(peer.Shown, peer.Online, Icon(peer.State?.Kind ?? "", peer.OS),
            peer.Online ? Words.Devices.StatusOnline : Words.Devices.StatusOffline,
            Sharing: sharing, SharingOff: peer.Online && peer.State != null && !sharing);
    }

    // Falls back to the device's system when it didn't say its kind.
    static Geometry? Icon(string kind, string os)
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
    async void OnLeave(object? sender, RoutedEventArgs e)
    {
        var alone = node.Peers.Length == 0;
        var owner = (Window)TopLevel.GetTopLevel(this)!;
        if (await Confirm.Ask(owner, Words.Leave.Ask, alone ? Words.Leave.Alone : Words.Leave.Kept, Words.Common.Leave))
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
            await Task.Run(() => xenon.Call<JsonElement>("leave", new { anyway }));
            node.Restart();
            return;
        }
        catch (InvalidOperationException failure)
        {
            leave.IsEnabled = true;
            leaveText.Text = Words.Leave.Network;
            if (await Confirm.Ask(owner, Words.Leave.Couldnt, Words.Leave.CouldntWhy(failure.Message), Words.Leave.Anyway))
            {
                await Leave(owner, anyway: true);
            }
        }
    }
}
