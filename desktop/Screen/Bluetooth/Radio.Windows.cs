using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using P = Windows.Devices.Bluetooth.GenericAttributeProfile.GattCharacteristicProperties;

namespace Xenon;

// Radio makes this computer another device's Bluetooth keyboard and mouse
// for Go's buddy. It is a Bluetooth LE keyboard (HID over GATT), since
// Windows keeps the classic keyboard for itself, and a nameless one, since
// Windows keeps an advertisement's name and appearance for itself: Android
// lists it, iPhones don't. The device's person taps it in its Bluetooth
// settings to pair, and once paired the device connects by itself while the
// keyboard is shown.
sealed class Radio
{
    record Op(string Do, string Name, byte[]? Descriptor, Report[]? Reports);

    record Report(byte Id, byte[] Data);

    // Linked is the device linked now and its GATT session.
    record Linked(string Name, string Session);

    const ushort hidService = 0x1812, hidInformation = 0x2a4a, reportMap = 0x2a4b, controlPoint = 0x2a4c, report = 0x2a4d, protocolMode = 0x2a4e, reportReference = 0x2908;
    const ushort batteryService = 0x180f, batteryLevel = 0x2a19;

    // Go's report ids and their sizes in bytes, as hid.go makes them.
    static readonly Dictionary<byte, int> sizes = new() { [1] = 8, [2] = 4, [3] = 2, [4] = 5, [5] = 6 };

    // HID 1.11, no country, normally connectable.
    static readonly byte[] information = [0x11, 0x01, 0x00, 0x02];
    const byte reportProtocol = 1, inputReport = 1, full = 100;

    static readonly TimeSpan pairing = TimeSpan.FromMinutes(2), linking = TimeSpan.FromSeconds(30);
    static readonly TimeSpan starting = TimeSpan.FromSeconds(5), answer = TimeSpan.FromSeconds(3), polling = TimeSpan.FromMilliseconds(250);

    // Windows can't rename a device it pairs with, so Radio keeps the
    // address of each device Pair took, by the name Go gave it.
    static readonly string namesFile = Path.Combine(Node.Home, "bluetooth.json");

    readonly List<GattServiceProvider> providers = []; // the HID service first
    readonly Dictionary<byte, GattLocalCharacteristic> reports = [];
    readonly Dictionary<string, ulong> names = Load();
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
    // returns once done. {"do":"pair","name":"pixel","descriptor":"BQEJ…"}
    // takes the device whose person taps this computer in its Bluetooth
    // settings and accepts within 2 minutes, under that name. link waits up
    // to 30 s for that device to connect and subscribe to the keyboard's
    // reports, send sends it reports, and forget removes the pairing.
    public async Task Run(string json)
    {
        var op = JsonSerializer.Deserialize<Op>(json, GoJson.Options)!;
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
                // The keyboard stays shown: a device that finds no keyboard
                // where it paired one stops connecting to it.
                linked = null;
                break;
            case "forget":
                await Forget(op.Name);
                break;
            default:
                throw Failure("bluetooth.cant_be_keyboard");
        }
    }

    // Close stops showing the keyboard, when Go stops.
    public void Close()
    {
        foreach (var provider in providers)
        {
            provider.StopAdvertising();
        }
    }

    async Task Pair(string name, byte[]? descriptor)
    {
        if (await Paired(name) != null)
        {
            return;
        }
        await Show(descriptor);
        // The device connects to pair, so the one that bonds now is it, whatever its own name.
        var before = (await Bonded()).ToHashSet();
        ulong bonded = 0;
        async Task<bool> Bonds() => (bonded = (await Bonded()).FirstOrDefault(address => !before.Contains(address))) != 0;
        if (!await Until(pairing, Bonds))
        {
            throw Failure("bluetooth.didnt_pair", new { device = name, computer = Environment.MachineName });
        }
        names[name] = bonded;
        Save();
    }

    async Task Link(string name, byte[]? descriptor)
    {
        var address = await Paired(name) ?? throw Failure("bluetooth.forgotten", new { device = name });
        await Show(descriptor);
        string? session = null;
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

    async Task Forget(string name)
    {
        if (linked?.Name == name)
        {
            linked = null;
        }
        if (!names.Remove(name, out var address))
        {
            return;
        }
        Save();
        using var device = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
        if (device?.DeviceInformation.Pairing is { IsPaired: true } bond)
        {
            await bond.UnpairAsync();
        }
    }

    // Show checks that Bluetooth is on and shows the keyboard with Go's
    // descriptor, until Close. Windows takes a service away when it stops
    // advertising it, so it advertises while xenon runs.
    async Task Show(byte[]? descriptor)
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync();
        if (adapter is not { IsPeripheralRoleSupported: true } || descriptor is not { Length: > 0 })
        {
            throw Failure("bluetooth.cant_be_keyboard");
        }
        if ((await adapter.GetRadioAsync())?.State != RadioState.On)
        {
            throw Failure("bluetooth.off");
        }
        if (providers.Count == 0)
        {
            providers.Add(await Keyboard(descriptor));
            providers.Add(await Battery());
        }
        foreach (var provider in providers.Where(provider => !Advertising(provider)))
        {
            provider.StartAdvertising(new() { IsConnectable = true, IsDiscoverable = provider == providers[0] });
        }
        if (!await Until(starting, () => Task.FromResult(providers.All(Advertising))))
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

    static async Task<GattServiceProvider> Battery()
    {
        var battery = await Service(batteryService);
        await Characteristic(battery, batteryLevel, P.Read, [full], GattProtectionLevel.Plain);
        return battery;
    }

    static async Task<GattServiceProvider> Service(ushort uuid)
    {
        var made = await GattServiceProvider.CreateAsync(BluetoothUuidHelper.FromShortId(uuid));
        Check(made.Error);
        return made.ServiceProvider;
    }

    static async Task<GattLocalCharacteristic> Characteristic(GattServiceProvider service, ushort uuid, P properties, byte[] value, GattProtectionLevel level = GattProtectionLevel.EncryptionRequired)
    {
        var parameters = new GattLocalCharacteristicParameters { CharacteristicProperties = properties, StaticValue = value.AsBuffer(), ReadProtectionLevel = level, WriteProtectionLevel = level };
        var made = await service.Service.CreateCharacteristicAsync(BluetoothUuidHelper.FromShortId(uuid), parameters);
        Check(made.Error);
        return made.Characteristic;
    }

    static void Check(BluetoothError error)
    {
        if (error != BluetoothError.Success)
        {
            throw Failure("bluetooth.cant_be_keyboard");
        }
    }

    static bool Advertising(GattServiceProvider provider) =>
        provider.AdvertisementStatus is GattServiceProviderAdvertisementStatus.Started or GattServiceProviderAdvertisementStatus.StartedWithoutAllAdvertisementData;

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

    // Paired is the address of the device Pair took under name while it is
    // still paired: going by its own Bluetooth name would take another phone
    // of the same name.
    async Task<ulong?> Paired(string name) =>
        names.TryGetValue(name, out var address) && (await Bonded()).Contains(address) ? address : null;

    static async Task<List<ulong>> Bonded()
    {
        var addresses = new List<ulong>();
        foreach (var info in await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)))
        {
            using var device = await BluetoothLEDevice.FromIdAsync(info.Id);
            if (device != null)
            {
                addresses.Add(device.BluetoothAddress);
            }
        }
        return addresses;
    }

    static Dictionary<string, ulong> Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, ulong>>(File.ReadAllText(namesFile)) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return []; // none paired yet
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
    static InvalidOperationException Failure(string word, object? args = null) => new(GoJson.Word(word, args));
}
