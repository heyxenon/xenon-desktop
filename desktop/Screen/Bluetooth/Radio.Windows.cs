using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;
using P = Windows.Devices.Bluetooth.GenericAttributeProfile.GattCharacteristicProperties;

namespace Xenon;

// Radio makes this computer another device's Bluetooth keyboard and mouse
// for Go's buddy, and serves a doorbell for iPhones. It is a Bluetooth LE
// keyboard (HID over GATT), since Windows keeps the classic keyboard for
// itself, and a nameless one, since Windows keeps an advertisement's name and
// appearance for itself: Android lists it, iPhones don't. People pair with it
// once in the device's own Bluetooth settings, and once paired the device
// connects by itself while the keyboard is shown.
sealed class Radio
{
    sealed record Op(string Do, string Device, byte[]? Descriptor, Report[]? Reports, string? Bell, string? Answer);

    sealed record Report(byte Id, byte[] Data);

    // Linked is the device linked now and its GATT session.
    sealed record Linked(string Name, string Session);

    const ushort hidService = 0x1812, hidInformation = 0x2a4a, reportMap = 0x2a4b, controlPoint = 0x2a4c, report = 0x2a4d, protocolMode = 0x2a4e, reportReference = 0x2908;

    // Go's report ids and their sizes in bytes, as hid.go makes them.
    static readonly Dictionary<byte, int> sizes = new() { [1] = 8, [2] = 4, [3] = 2, [4] = 5, [5] = 6 };

    // HID 1.11, no country, normally connectable.
    static readonly byte[] information = [0x11, 0x01, 0x00, 0x02];
    const byte reportProtocol = 1, inputReport = 1;

    static readonly TimeSpan linking = TimeSpan.FromSeconds(30), starting = TimeSpan.FromSeconds(5), answer = TimeSpan.FromSeconds(3), polling = TimeSpan.FromMilliseconds(250);

    // Windows can't rename a device it pairs with, so Radio keeps the
    // address of each device Know took, by the name Go gave it.
    static readonly string namesFile = Path.Combine(Node.Home, "bluetooth.json");

    GattServiceProvider? keyboard;
    readonly Dictionary<byte, GattLocalCharacteristic> reports = [];
    readonly Dictionary<string, ulong> names = Load();
    readonly Doorbell doorbell = new();
    Linked? linked;

    // Present says this computer's Bluetooth can be a Bluetooth LE keyboard.
    public static bool Present
    {
        get
        {
            try
            {
                return BluetoothAdapter.GetDefaultAsync().AsTask().Result is { IsPeripheralRoleSupported: true };
            }
            catch (Exception)
            {
                return false; // no Bluetooth service
            }
        }
    }

    // Run does op as Go's Host.Radio gives it, a control.Op as JSON, and
    // returns once done. {"do":"show","descriptor":"BQEJ…"} serves the
    // doorbell, and the keyboard for devices to pair with. ring rings the
    // doorbell for device, and know also takes the paired device that answers
    // as device. link waits up to 30 s for that device to connect and
    // subscribe to the keyboard's reports, and send sends it reports.
    public async Task Run(string json)
    {
        var op = JsonSerializer.Deserialize<Op>(json, GoJson.Options)!;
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
                // The keyboard stays shown: a device that finds no keyboard
                // where it paired one stops connecting to it.
                linked = null;
                break;
            default:
                throw Failure("bluetooth.cant_be_keyboard");
        }
    }

    // Close stops showing the keyboard and the doorbell, when Go stops.
    public void Close()
    {
        keyboard?.StopAdvertising();
        doorbell.Close();
    }

    // Ring rings the doorbell for op's device and returns the GATT session
    // of the device that answered.
    async Task<string> Ring(Op op)
    {
        await On();
        await doorbell.Serve();
        return await doorbell.Ring(op.Bell ?? "", op.Answer ?? "", op.Device);
    }

    // Know rings op's device and takes the paired device that answers as it.
    async Task Know(Op op)
    {
        using var device = await BluetoothLEDevice.FromIdAsync(await Ring(op));
        if (device == null || !await Bonded(device.BluetoothAddress))
        {
            throw Failure("bluetooth.not_paired", new { device = op.Device });
        }
        names[op.Device] = device.BluetoothAddress;
        Save();
    }

    async Task Link(string name, byte[]? descriptor)
    {
        var address = await Known(name) ?? throw Failure("bluetooth.forgotten", new { device = name });
        string? session = await SessionOf(address);
        if (session != null)
        {
            linked = new(name, session); // linked already: a phone holding the link can stop the advertisement
            return;
        }
        await Show(descriptor);
        if (!await Until(linking, async () => (session = await SessionOf(address)) != null))
        {
            throw Failure("bluetooth.didnt_answer", new { device = name });
        }
        linked = new(name, session!);
    }

    async Task Send(string name, Report[] sent)
    {
        foreach (var r in sent)
        {
            var client = linked?.Name == name && reports.TryGetValue(r.Id, out var input) ? Subscribed(input, linked.Session) : null;
            if (client == null)
            {
                throw Failure("bluetooth.didnt_answer", new { device = name });
            }
            try
            {
                var notified = await reports[r.Id].NotifyValueAsync(r.Data.AsBuffer(), client).AsTask().WaitAsync(answer);
                if (notified.Status != GattCommunicationStatus.Success)
                {
                    throw Failure("bluetooth.didnt_answer", new { device = name });
                }
            }
            catch (TimeoutException)
            {
                throw Failure("bluetooth.didnt_answer", new { device = name });
            }
        }
    }

    // Show checks that Bluetooth is on and shows the doorbell, and the
    // keyboard with Go's descriptor, until Close. Windows takes a service
    // away when it stops advertising it, so it advertises while xenon runs.
    async Task Show(byte[]? descriptor)
    {
        await On();
        // The keyboard is shown even when the doorbell can't be.
        var served = doorbell.Serve();
        if (descriptor is not { Length: > 0 })
        {
            throw Failure("bluetooth.cant_be_keyboard");
        }
        keyboard ??= await Keyboard(descriptor);
        // Windows refuses to start an advertisement that is on already.
        if (keyboard.AdvertisementStatus is GattServiceProviderAdvertisementStatus.Created or GattServiceProviderAdvertisementStatus.Stopped or GattServiceProviderAdvertisementStatus.Aborted)
        {
            keyboard.StartAdvertising(new() { IsConnectable = true, IsDiscoverable = true });
        }
        if (!await Until(starting, () => Task.FromResult(keyboard.AdvertisementStatus is GattServiceProviderAdvertisementStatus.Started or GattServiceProviderAdvertisementStatus.StartedWithoutAllAdvertisementData)))
        {
            throw Failure("bluetooth.off");
        }
        await served;
    }

    static async Task On()
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync();
        if (adapter is not { IsPeripheralRoleSupported: true })
        {
            throw Failure("bluetooth.cant_be_keyboard");
        }
        if ((await adapter.GetRadioAsync())?.State != RadioState.On)
        {
            throw Failure("bluetooth.off");
        }
    }

    // Keyboard is the HID service with Go's descriptor as its report map and
    // an input report for each of Go's report ids. HID over GATT is read only
    // over an encrypted link, which makes the device pair the first time.
    async Task<GattServiceProvider> Keyboard(byte[] descriptor)
    {
        var hid = await Service(hidService);
        await Characteristic(hid, hidInformation, P.Read, information);
        await Characteristic(hid, reportMap, P.Read, descriptor);
        await Characteristic(hid, controlPoint, P.WriteWithoutResponse, [0]);
        await Characteristic(hid, protocolMode, P.Read | P.WriteWithoutResponse, [reportProtocol]);
        foreach (var (id, size) in sizes)
        {
            var input = await Characteristic(hid, report, P.Read | P.Notify, new byte[size]);
            var reference = new GattLocalDescriptorParameters { StaticValue = new byte[] { id, inputReport }.AsBuffer(), ReadProtectionLevel = GattProtectionLevel.EncryptionRequired };
            Check((await input.CreateDescriptorAsync(BluetoothUuidHelper.FromShortId(reportReference), reference)).Error);
            reports[id] = input;
        }
        return hid;
    }


    static async Task<GattServiceProvider> Service(ushort uuid)
    {
        var made = await GattServiceProvider.CreateAsync(BluetoothUuidHelper.FromShortId(uuid));
        Check(made.Error);
        return made.ServiceProvider;
    }

    static async Task<GattLocalCharacteristic> Characteristic(GattServiceProvider service, ushort uuid, P properties, byte[] value)
    {
        const GattProtectionLevel encrypted = GattProtectionLevel.EncryptionRequired;
        var parameters = new GattLocalCharacteristicParameters { CharacteristicProperties = properties, StaticValue = value.AsBuffer(), ReadProtectionLevel = encrypted, WriteProtectionLevel = encrypted };
        var made = await service.Service.CreateCharacteristicAsync(BluetoothUuidHelper.FromShortId(uuid), parameters);
        Check(made.Error);
        return made.Characteristic;
    }

    public static void Check(BluetoothError error)
    {
        if (error != BluetoothError.Success)
        {
            throw Failure("bluetooth.cant_be_keyboard");
        }
    }


    // SessionOf is the GATT session of the device at address once it
    // subscribed to the keyboard's reports, or null.
    async Task<string?> SessionOf(ulong address)
    {
        foreach (var client in reports[1].SubscribedClients.Where(client => client.Session.SessionStatus == GattSessionStatus.Active))
        {
            using var device = await BluetoothLEDevice.FromIdAsync(client.Session.DeviceId.Id);
            if (device?.BluetoothAddress == address)
            {
                return client.Session.DeviceId.Id;
            }
        }
        return null;
    }

    static GattSubscribedClient? Subscribed(GattLocalCharacteristic input, string session) =>
        input.SubscribedClients.FirstOrDefault(client => client.Session.DeviceId.Id == session && client.Session.SessionStatus == GattSessionStatus.Active);

    // Known is the address of the device Know took under name while it is
    // still paired: going by its own Bluetooth name would take another phone
    // of the same name.
    async Task<ulong?> Known(string name) =>
        names.TryGetValue(name, out var address) && await Bonded(address) ? address : null;

    // Bonded says whether the device at address is paired with this computer,
    // over Bluetooth LE or classic: a dual-mode phone that paired from its
    // Bluetooth settings may have bonded over classic only.
    static async Task<bool> Bonded(ulong address)
    {
        using var le = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
        if (le?.DeviceInformation.Pairing.IsPaired == true)
        {
            return true;
        }
        using var classic = await BluetoothDevice.FromBluetoothAddressAsync(address);
        return classic?.DeviceInformation.Pairing.IsPaired == true;
    }

    static Dictionary<string, ulong> Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, ulong>>(File.ReadAllText(namesFile)) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return []; // none known yet
        }
    }

    void Save()
    {
        Directory.CreateDirectory(Node.Home);
        File.WriteAllText(namesFile, JsonSerializer.Serialize(names));
    }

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
