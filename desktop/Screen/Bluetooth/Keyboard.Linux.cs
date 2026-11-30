using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// Keyboard is this computer as a Bluetooth LE keyboard, mouse and
// touchscreen (HID over GATT): the HID service with Go's descriptor as its
// report map and an input report for each of Go's report ids, and a battery
// service. BlueZ serves the device information service itself.
sealed class Keyboard
{
    const string path = "/dev/xenon/keyboard";

    // Go's report ids and their sizes in bytes, as hid.go makes them.
    static readonly Dictionary<byte, int> sizes = new() { [1] = 8, [2] = 4, [3] = 2, [4] = 5, [5] = 6 };

    // HID over GATT reads its attributes only over an encrypted link, which
    // makes the device pair the first time it reads one.
    static readonly string[] read = ["encrypt-read"], input = ["encrypt-read", "encrypt-notify"];
    static readonly string[] write = ["write-without-response"], readWrite = ["read", "write-without-response"];

    const ushort hidService = 0x1812, hidInformation = 0x2a4a, reportMap = 0x2a4b, controlPoint = 0x2a4c, report = 0x2a4d, protocolMode = 0x2a4e, reportReference = 0x2908;
    const ushort batteryService = 0x180f, batteryLevel = 0x2a19;

    // HID 1.11, no country, normally connectable.
    static readonly byte[] information = [0x11, 0x01, 0x00, 0x02];
    const byte reportProtocol = 1, inputReport = 1, full = 100;

    readonly DBusConnection bus;
    readonly GattManager1 manager;
    readonly Dictionary<byte, GattCharacteristic> reports = [];
    readonly List<IGattObject> objects = [];

    Keyboard(DBusConnection bus, string adapter, byte[] descriptor)
    {
        this.bus = bus;
        manager = new DBusService(bus, "org.bluez").CreateGattManager1(adapter);
        var hid = Add(new GattService(bus, $"{path}/hid", hidService));
        Add(new GattCharacteristic(bus, $"{hid.Path}/information", hid, hidInformation, read, information));
        Add(new GattCharacteristic(bus, $"{hid.Path}/map", hid, reportMap, read, descriptor));
        Add(new GattCharacteristic(bus, $"{hid.Path}/control", hid, controlPoint, write, [0]));
        Add(new GattCharacteristic(bus, $"{hid.Path}/mode", hid, protocolMode, readWrite, [reportProtocol]));
        foreach (var (id, size) in sizes)
        {
            var characteristic = Add(new GattCharacteristic(bus, $"{hid.Path}/report{id}", hid, report, input, new byte[size]));
            Add(new GattDescriptor(bus, $"{characteristic.Path}/reference", characteristic, reportReference, read, [id, inputReport]));
            reports[id] = characteristic;
        }
        var battery = Add(new GattService(bus, $"{path}/battery", batteryService));
        Add(new GattCharacteristic(bus, $"{battery.Path}/level", battery, batteryLevel, ["read", "notify"], [full]));
    }

    // Serve has BlueZ serve the keyboard with Go's descriptor as its report
    // map, on the adapter at adapter, until Stop.
    public static async Task<Keyboard> Serve(DBusConnection bus, string adapter, byte[] descriptor)
    {
        var keyboard = new Keyboard(bus, adapter, descriptor);
        bus.AddMethodHandlers([new GattApplication(bus, path, [.. keyboard.objects]), .. keyboard.objects.Cast<IPathMethodHandler>()]);
        try
        {
            await keyboard.manager.RegisterApplicationAsync(path, []);
        }
        catch (DBusErrorReplyException)
        {
            keyboard.RemoveHandlers();
            throw;
        }
        return keyboard;
    }

    // Stop has BlueZ stop serving the keyboard, which drops every device's
    // subscription to it.
    public async Task Stop()
    {
        try
        {
            await manager.UnregisterApplicationAsync(path);
        }
        catch (DBusErrorReplyException)
        {
            // BlueZ let it go already, as it does when the adapter goes.
        }
        RemoveHandlers();
    }

    // Subscribed says a device subscribed to the keyboard's reports, which it
    // does over its LE link. BlueZ keeps a bonded device's subscription after
    // that link drops, so it says the link is up only on a keyboard served
    // since the link began.
    public bool Subscribed => reports[1].Notifying;

    // Send sends one of Go's reports to the devices that listen.
    public void Send(byte id, byte[] data)
    {
        if (reports.TryGetValue(id, out var characteristic))
        {
            characteristic.Notify(data);
        }
    }

    void RemoveHandlers() => bus.RemoveMethodHandlers([path, .. objects.Select(o => o.Path)]);

    T Add<T>(T o) where T : IGattObject
    {
        objects.Add(o);
        return o;
    }
}
