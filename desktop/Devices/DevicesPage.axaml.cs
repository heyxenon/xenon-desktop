using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Xenon;

// Controllable says the device runs xenon and is online, so it can be
// watched and controlled; Device is the network's name for it.
record DeviceRow(string Name, bool Online, Geometry? Icon, string Status, bool Controllable = false, string Device = "")
{
    public string Spoken => $"{Name}, {Status}";
}

sealed partial class DevicesPage : UserControl
{
    const int CodeLength = 6;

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
        DeviceRow[] here = [new(node.Name ?? "", true, Icon(Node.Kind, ""), Words.Devices.ThisComputer)];
        devices.ItemsSource = here.Concat(node.Peers.Select(Row)).ToArray();
        showing.IsVisible = screens.Watchers.Length > 0;
        showingText.Text = Words.Share.ShowingComputer(string.Join(", ", screens.Watchers));
    }

    static DeviceRow Row(Peer peer)
    {
        return new(peer.Shown, peer.Online, Icon(peer.State?.Kind ?? "", peer.OS),
            peer.Online ? Words.Devices.StatusOnline : Words.Devices.StatusOffline,
            Controllable: peer.Online && peer.State != null, Device: peer.Name);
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

    // Only digits go in, as the code is six of them.
    void OnCodeTyped(object? sender, TextChangedEventArgs e)
    {
        var digits = new string((code.Text ?? "").Where(char.IsAsciiDigit).ToArray());
        if (digits != code.Text)
        {
            code.Text = digits;
            code.CaretIndex = digits.Length;
        }
        add.IsEnabled = digits.Length == CodeLength;
    }

    void OnCodeKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Avalonia.Input.Key.Enter && add.IsEnabled)
        {
            e.Handled = true;
            OnAdd(sender, e);
        }
    }

    // The device added shows up in the list once it joins.
    async void OnAdd(object? sender, RoutedEventArgs e)
    {
        if (node.Xenon is not { } xenon)
        {
            return;
        }
        var typed = code.Text ?? "";
        add.IsEnabled = false;
        add.Content = Words.Devices.Adding;
        refused.IsVisible = false;
        try
        {
            await Task.Run(() => xenon.Call<JsonElement>("devices.add", new { code = typed }));
            code.Text = "";
        }
        catch (InvalidOperationException failure)
        {
            refused.Text = failure.Message;
            refused.IsVisible = true;
            add.IsEnabled = true;
        }
        add.Content = Words.Devices.Add;
    }

    // Control opens the device's screen and takes control, which its person
    // may refuse; the screen then stays open to watch.
    void OnControl(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is DeviceRow row)
        {
            WatchWindow.ControlNext(row.Device);
            _ = screens.Watch(row.Device);
        }
    }

    void OnStopShowing(object? sender, RoutedEventArgs e) => _ = screens.StopShowing();
}
