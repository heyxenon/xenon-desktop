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
        thisDevice.Text = Words.Devices.This(node.Name ?? "");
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

    // A device online that shows its screen opens here, controlled when
    // something can press on it. The others are only listed.
    ChoiceRow Row(Peer peer)
    {
        var status = peer.Online ? Words.Devices.StatusOnline : Words.Devices.StatusOffline;
        var row = new ChoiceRow(peer.Shown, status, ChoiceMark.None, Icon(peer.State?.Kind ?? "", peer.OS), peer.Online);
        if (peer.Online && peer.ShowsScreen)
        {
            var control = node.CanPress(peer.Name);
            ToolTip.SetTip(row, control ? Words.Control.Take : Words.Control.Watch);
            row.Click += (_, _) => Open(peer.Name, control);
        }
        else
        {
            row.IsHitTestVisible = row.Focusable = false;
        }
        return row;
    }

    void Open(string device, bool control)
    {
        if (control)
        {
            WatchWindow.ControlNext(device);
        }
        _ = screens.Watch(device);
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
    async void OnLeave(object? sender, RoutedEventArgs e)
    {
        var alone = node.Peers.Length == 0;
        var owner = (Window)TopLevel.GetTopLevel(this)!;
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
            await Task.Run(() => xenon.Call<JsonElement>("leave", new { anyway }));
            node.Restart();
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
