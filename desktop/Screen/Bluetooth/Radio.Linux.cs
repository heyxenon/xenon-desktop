using System.Text.Json;
using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// Radio makes this computer another device's Bluetooth keyboard and mouse
// for Go's buddy, through BlueZ, and serves a doorbell for iPhones. It is a
// Bluetooth LE keyboard: a classic one needs the Bluetooth ports BlueZ's
// input plugin keeps for the keyboards of this computer, and iPhones take LE
// keyboards and mice. People pair with it once in the device's own Bluetooth
// settings, and this computer's own agent answers any question it asks.
sealed class Radio
{
    sealed record Op(string Do, string Device, byte[]? Descriptor, Report[]? Reports, string? Bell, string? Answer);

    sealed record Report(byte Id, byte[] Data);

    sealed record Device(string Path, string Name, bool Paired, bool Connected);

    const string adapterInterface = "org.bluez.Adapter1", deviceInterface = "org.bluez.Device1";
    const string advertised = "/dev/xenon/advertisement";

    static readonly TimeSpan linking = TimeSpan.FromSeconds(30);
    static readonly TimeSpan polling = TimeSpan.FromMilliseconds(250);

    DBusConnection? bus;
    string adapter = "";
    string alias = ""; // this computer's Bluetooth name
    bool powered;
    Keyboard? keyboard;
    Advertisement? advertisement;
    Doorbell? doorbell;
    Device? linked;

    BlueZ BlueZ => new(bus!);

    // Present says this computer has a Bluetooth adapter.
    public static bool Present => Directory.Exists("/sys/class/bluetooth") && Directory.EnumerateFileSystemEntries("/sys/class/bluetooth").Any();

    // Run does op as Go's Host.Radio gives it, a control.Op as JSON, and
    // returns once done. {"do":"show","descriptor":"BQEJ…"} serves the
    // doorbell, and the keyboard for devices to pair with. ring rings the
    // doorbell for device, and know also names the paired device that answers
    // device. link waits up to 30 s for that device to connect and subscribe
    // to the keyboard's reports, send sends it reports, and unlink lets it go.
    public async Task Run(string json)
    {
        var op = JsonSerializer.Deserialize<Op>(json, GoJson.Options)!;
        if (op.Do != "send") // a send goes to the device linked already, and quickly
        {
            await Open();
        }
        switch (op.Do)
        {
            case "show":
                await Show(op.Descriptor);
                break;
            case "ring":
                await Ring(op);
                break;
            case "know":
                await Know(op);
                break;
            case "link":
                await Link(op.Device, op.Descriptor);
                break;
            case "send":
                await Send(op.Device, op.Reports ?? []);
                break;
            case "unlink":
                await Unlink(op.Device);
                break;
            default:
                throw Failure("bluetooth.cant_be_keyboard");
        }
    }

    // Close lets go of the device linked now and closes the doorbell, when Go stops.
    public async Task Close()
    {
        if (bus == null)
        {
            return;
        }
        try
        {
            await LetGo(linked);
            if (doorbell != null)
            {
                await doorbell.Close();
            }
        }
        catch (DBusExceptionBase)
        {
            // BlueZ stopped first, which let go of everything.
        }
    }

    // Show serves the doorbell, and while no device is linked the keyboard,
    // discoverable so a device can pair with it in its Bluetooth settings.
    async Task Show(byte[]? descriptor)
    {
        // The keyboard is shown even when the doorbell can't be, as on an
        // adapter with one advertisement.
        var served = ServeDoorbell();
        if (linked == null)
        {
            await Serve(descriptor);
            await Advertise(discoverable: true);
        }
        await served;
    }

    // Ring rings the doorbell for op's device and returns the BlueZ path of
    // the device that answered.
    async Task<string> Ring(Op op)
    {
        await ServeDoorbell();
        return await doorbell!.Ring(op.Bell ?? "", op.Answer ?? "", op.Device);
    }

    // Know rings op's device and names the paired device that answers after
    // it, on this computer only, as its links find it. An older pairing of
    // the same name gets its own name back, so the name finds one device.
    async Task Know(Op op)
    {
        var answered = await Ring(op);
        var devices = await Devices();
        var device = devices.FirstOrDefault(known => known.Path == answered && known.Paired) ?? throw Failure("bluetooth.not_paired", new { device = op.Device });
        foreach (var older in devices.Where(known => known.Paired && known.Name == op.Device && known.Path != device.Path))
        {
            await BlueZ.Rename(older.Path, "");
        }
        await BlueZ.Rename(device.Path, op.Device);
    }

    // Link takes device as linked once it subscribes to a keyboard served
    // afresh; its Connected also counts a classic audio link, so it only
    // tells that the device went away.
    async Task Link(string name, byte[]? descriptor)
    {
        var device = await Known(name) ?? throw Failure("bluetooth.forgotten", new { device = name });
        if (linked?.Path == device.Path && keyboard!.Subscribed && device.Connected)
        {
            return;
        }
        await Serve(descriptor);
        await Advertise(discoverable: false);
        var subscribed = await Until(linking, () => Task.FromResult(keyboard!.Subscribed));
        await StopAdvertising();
        if (!subscribed)
        {
            throw Failure("bluetooth.didnt_answer", new { device = name });
        }
        linked = device;
    }

    async Task Send(string name, Report[] reports)
    {
        if (linked?.Name != name || !keyboard!.Subscribed || !await BlueZ.Connected(linked.Path))
        {
            throw Failure("bluetooth.didnt_answer", new { device = name });
        }
        foreach (var report in reports)
        {
            keyboard!.Send(report.Id, report.Data);
        }
    }

    async Task Unlink(string name)
    {
        if (linked == null || linked.Name == name)
        {
            await LetGo(await Known(name));
        }
    }

    // Open connects to BlueZ once and reads this computer's adapter.
    async Task Open()
    {
        try
        {
            bus ??= await BlueZ.Connect();
            var (path, interfaces) = (await BlueZ.Objects()).First(o => o.Value.ContainsKey(adapterInterface));
            var properties = interfaces[adapterInterface];
            (adapter, alias, powered) = (path.ToString(), properties["Alias"].GetString(), properties["Powered"].GetBool());
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException)
        {
            throw Failure("bluetooth.cant_be_keyboard"); // no Bluetooth service or adapter
        }
    }

    // Serve checks that Bluetooth is on and has BlueZ serve the keyboard
    // afresh with Go's descriptor.
    async Task Serve(byte[]? descriptor)
    {
        if (!powered)
        {
            throw Failure("bluetooth.off");
        }
        await StopServing();
        if (descriptor is not { Length: > 0 })
        {
            throw Failure("bluetooth.cant_be_keyboard");
        }
        try
        {
            keyboard = await Keyboard.Serve(bus!, adapter, descriptor);
        }
        catch (DBusErrorReplyException)
        {
            throw Failure("bluetooth.cant_be_keyboard"); // e.g. an adapter without Bluetooth LE
        }
    }

    async Task ServeDoorbell()
    {
        if (!powered)
        {
            throw Failure("bluetooth.off");
        }
        doorbell ??= new Doorbell(bus!, adapter);
        try
        {
            await doorbell.Serve();
        }
        catch (DBusErrorReplyException)
        {
            throw Failure("bluetooth.cant_be_keyboard"); // e.g. an adapter without Bluetooth LE
        }
    }

    // StopServing ends the link too, which was to this keyboard.
    async Task StopServing()
    {
        linked = null;
        if (keyboard is { } stopping)
        {
            keyboard = null;
            await stopping.Stop();
        }
    }

    async Task Advertise(bool discoverable)
    {
        await StopAdvertising();
        advertisement = await Advertisement.Start(bus!, adapter, advertised, Gatt.Uuid(0x1812), alias, discoverable);
    }

    async Task StopAdvertising()
    {
        if (advertisement is { } stopping)
        {
            advertisement = null;
            await stopping.Stop();
        }
    }

    // LetGo stops advertising, disconnects device and stops serving the
    // keyboard, so it has its own keyboard back and doesn't connect again.
    async Task LetGo(Device? device)
    {
        await StopAdvertising();
        if (device is { Connected: true })
        {
            await BlueZ.Disconnect(device.Path);
        }
        await StopServing();
    }

    // Known is the paired device Know named name: going by its own Bluetooth
    // name would take another phone of the same name.
    async Task<Device?> Known(string name) => (await Devices()).FirstOrDefault(device => device.Paired && device.Name == name);

    async Task<Device[]> Devices() =>
        [.. from o in await BlueZ.Objects()
            where o.Value.ContainsKey(deviceInterface) && o.Key.ToString().StartsWith(adapter + "/", StringComparison.Ordinal)
            let properties = o.Value[deviceInterface]
            select new Device(
                o.Key.ToString(),
                properties.TryGetValue("Alias", out var deviceName) ? deviceName.GetString() : "",
                properties["Paired"].GetBool(),
                properties["Connected"].GetBool())];

    static async Task<bool> Until(TimeSpan limit, Func<Task<bool>> ready)
    {
        var end = DateTime.UtcNow + limit;
        while (!await ready())
        {
            if (DateTime.UtcNow >= end)
            {
                return false;
            }
            await Task.Delay(polling);
        }
        return true;
    }

    // Failure is why an op failed, as a word Go hands on to whoever asked.
    public static InvalidOperationException Failure(string word, object? args = null) => new(GoJson.Word(word, args));
}

// BlueZ is the calls Radio makes of BlueZ itself.
readonly struct BlueZ(DBusConnection bus)
{
    readonly DBusService service = new(bus, "org.bluez");

    // Connect opens a connection of xenon's own, which can serve objects.
    public static async Task<DBusConnection> Connect()
    {
        var bus = new DBusConnection(DBusAddress.System ?? throw new InvalidOperationException("no system bus"));
        await bus.ConnectAsync();
        return bus;
    }

    public Task<Dictionary<ObjectPath, Dictionary<string, Dictionary<string, VariantValue>>>> Objects() =>
        service.CreateObjectManager("/").GetManagedObjectsAsync();

    public async Task<bool> Connected(string device)
    {
        try
        {
            return await service.CreateDevice1(device).GetConnectedAsync();
        }
        catch (DBusErrorReplyException)
        {
            return false; // the pairing is gone
        }
    }

    public async Task Disconnect(string device)
    {
        try
        {
            await service.CreateDevice1(device).DisconnectAsync();
        }
        catch (DBusErrorReplyException)
        {
            // It went already.
        }
    }

    // Rename names device on this computer only, as its links find it; "" gives it its own name back.
    public Task Rename(string device, string name) => service.CreateDevice1(device).SetAliasAsync(name);
}
