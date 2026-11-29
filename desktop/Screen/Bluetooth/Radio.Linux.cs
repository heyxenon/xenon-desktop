using System.Text.Json;
using System.Text.RegularExpressions;
using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// Radio makes this computer another device's Bluetooth keyboard and mouse
// for Go's buddy, through BlueZ. It is a Bluetooth LE keyboard: a classic one
// needs the Bluetooth ports BlueZ's input plugin keeps for the keyboards of
// this computer, and iPhones take LE keyboards and mice. An LE keyboard waits
// for the device to connect, so pairing waits for its person to tap this
// computer in its Bluetooth settings.
sealed partial class Radio
{
    record Op(string Do, string Name, byte[]? Descriptor, Report[]? Reports);

    record Report(byte Id, byte[] Data);

    record Device(string Path, string Name, bool Paired, bool Connected);

    const string adapterInterface = "org.bluez.Adapter1", deviceInterface = "org.bluez.Device1";

    static readonly TimeSpan pairing = TimeSpan.FromMinutes(2), linking = TimeSpan.FromSeconds(30), hearing = TimeSpan.FromSeconds(5);
    static readonly TimeSpan polling = TimeSpan.FromMilliseconds(250);

    DBusConnection? bus;
    string adapter = "";
    string alias = ""; // this computer's Bluetooth name
    bool powered;
    Keyboard? keyboard;
    Advertisement? advertisement;
    Device? linked;

    BlueZ BlueZ => new(bus!);

    // Run does op as Go's Host.Radio gives it, a control.Op as JSON, and
    // returns once done. {"do":"pair","name":"iPhone","descriptor":"BQEJ…"}
    // pairs with the device with that Bluetooth name: one paired already, or
    // one whose person taps this computer in its Bluetooth settings and
    // accepts within 2 minutes. link waits up to 30 s for that paired device
    // to connect, send sends it reports, unlink lets it go, and forget also
    // removes the pairing.
    public async Task Run(string json)
    {
        var op = JsonSerializer.Deserialize<Op>(json, GoJson.Options)!;
        if (op.Do != "send") // a send goes to the device linked already, and quickly
        {
            await Open();
        }
        switch (op.Do)
        {
            case "pair":
                await Pair(op.Name, op.Descriptor);
                break;
            case "link":
                await Link(op.Name, op.Descriptor);
                break;
            case "send":
                await Send(op.Name, op.Reports ?? []);
                break;
            case "unlink":
                await Unlink(op.Name);
                break;
            case "forget":
                await Forget(op.Name);
                break;
            default:
                throw Failure("bluetooth.cant_be_keyboard");
        }
    }

    // Close lets go of the device linked now, when Go stops.
    public async Task Close()
    {
        if (bus == null)
        {
            return;
        }
        try
        {
            await LetGo(linked);
        }
        catch (DBusExceptionBase)
        {
            // BlueZ stopped first, which let go of everything.
        }
    }

    async Task Pair(string name, byte[]? descriptor)
    {
        await Serve(descriptor);
        if (await Paired(name) != null)
        {
            return;
        }
        // The device connects to pair, so the one that bonds now is it, whatever its own name.
        var before = (await Devices()).Where(device => device.Paired).Select(device => device.Path).ToHashSet();
        async Task<Device?> Bonded() => (await Devices()).FirstOrDefault(device => device.Paired && !before.Contains(device.Path));
        Device? bonded = null;
        var agent = await PairingAgent.Start(bus!);
        try
        {
            await Advertise(discoverable: true);
            if (!await Until(pairing, async () => await Bonded() != null))
            {
                throw Failure("bluetooth.didnt_pair", new { device = name, computer = alias });
            }
            bonded = await Bonded();
            await BlueZ.Rename(bonded!.Path, name);
        }
        finally
        {
            await agent.Stop();
            // It connected to pair; it has its own keyboard back until a press links it.
            await LetGo(bonded);
        }
    }

    async Task Link(string name, byte[]? descriptor)
    {
        await Serve(descriptor);
        var device = await Paired(name) ?? throw Failure("bluetooth.forgotten", new { device = name });
        if (linked?.Path == device.Path && device.Connected)
        {
            return;
        }
        await Advertise(discoverable: false);
        var connected = await Until(linking, async () => await Paired(name) is { Connected: true });
        await StopAdvertising();
        if (!connected)
        {
            throw Failure("bluetooth.didnt_answer", new { device = name });
        }
        // A device that hasn't heard this keyboard yet asks to once connected; reports before that are lost.
        await Until(hearing, () => Task.FromResult(keyboard!.Heard));
        linked = device;
    }

    async Task Send(string name, Report[] reports)
    {
        if (linked == null || !Named(linked.Name, name) || !await BlueZ.Connected(linked.Path))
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
        if (linked == null || Named(linked.Name, name))
        {
            await LetGo(await Paired(name));
        }
    }

    async Task Forget(string name)
    {
        if (await Paired(name) is not { } device)
        {
            return;
        }
        await LetGo(device);
        await BlueZ.Remove(adapter, device.Path);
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
    // with Go's descriptor, once.
    async Task Serve(byte[]? descriptor)
    {
        if (!powered)
        {
            throw Failure("bluetooth.off");
        }
        if (keyboard != null)
        {
            return;
        }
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

    async Task Advertise(bool discoverable)
    {
        await StopAdvertising();
        advertisement = await Advertisement.Start(bus!, adapter, alias, discoverable);
    }

    async Task StopAdvertising()
    {
        if (advertisement is { } stopping)
        {
            advertisement = null;
            await stopping.Stop();
        }
    }

    // LetGo stops advertising and disconnects device, so it has its own
    // keyboard back and doesn't connect again.
    async Task LetGo(Device? device)
    {
        linked = null;
        await StopAdvertising();
        if (device is { Connected: true })
        {
            await BlueZ.Disconnect(device.Path);
        }
    }

    // Paired is the paired device whose Bluetooth name, or the name Pair gave
    // it, has all of name's words.
    async Task<Device?> Paired(string name) => (await Devices()).FirstOrDefault(device => device.Paired && Named(device.Name, name));

    async Task<Device[]> Devices() =>
        [.. from o in await BlueZ.Objects()
            where o.Value.ContainsKey(deviceInterface) && o.Key.ToString().StartsWith(adapter + "/")
            let properties = o.Value[deviceInterface]
            select new Device(
                o.Key.ToString(),
                properties.TryGetValue("Alias", out var deviceName) ? deviceName.GetString() : "",
                properties["Paired"].GetBool(),
                properties["Connected"].GetBool())];

    // Named is true when device's name has all of name's words, e.g. "iPhone"
    // in "Gokul's iPhone". A blank name matches nothing.
    static bool Named(string device, string name)
    {
        var wanted = Words(name);
        return wanted.Length > 0 && wanted.All(Words(device).Contains);
    }

    static string[] Words(string name) => [.. NotWord().Split(name.ToLowerInvariant()).Where(word => word.Length > 0)];

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+")]
    private static partial Regex NotWord();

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
    static InvalidOperationException Failure(string word, object? args = null) => new(GoJson.Word(word, args));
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

    // Rename names device on this computer only, as its links find it.
    public Task Rename(string device, string name) => service.CreateDevice1(device).SetAliasAsync(name);

    public Task Remove(string adapter, string device) => service.CreateAdapter1(adapter).RemoveDeviceAsync(device);
}
