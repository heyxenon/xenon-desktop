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

    static readonly string hidService = Gatt.Uuid(0x1812), hidInformation = Gatt.Uuid(0x2a4a), reportMap = Gatt.Uuid(0x2a4b), controlPoint = Gatt.Uuid(0x2a4c), report = Gatt.Uuid(0x2a4d), protocolMode = Gatt.Uuid(0x2a4e);
    const ushort reportReference = 0x2908;
    static readonly string batteryService = Gatt.Uuid(0x180f), batteryLevel = Gatt.Uuid(0x2a19);

    // HID 1.11, no country, normally connectable.
    static readonly byte[] information = [0x11, 0x01, 0x00, 0x02];
    const byte reportProtocol = 1, inputReport = 1, full = 100;

    readonly Dictionary<byte, GattCharacteristic> reports = [];
    readonly List<IGattObject> objects = [];

    Keyboard(DBusConnection bus, byte[] descriptor)
    {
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
        // An iPhone pairing from xenon reads this, which makes it pair right there.
        var pairing = Add(new GattService(bus, $"{path}/pairing", Gatt.Pairing));
        Add(new GattCharacteristic(bus, $"{pairing.Path}/paired", pairing, Gatt.Paired, read, [1]));
    }

    // Serve has BlueZ serve the keyboard with Go's descriptor as its report
    // map, on the adapter at adapter.
    public static async Task<Keyboard> Serve(DBusConnection bus, string adapter, byte[] descriptor)
    {
        var keyboard = new Keyboard(bus, descriptor);
        IPathMethodHandler[] handlers = [new GattApplication(bus, path, [.. keyboard.objects]), .. keyboard.objects.Cast<IPathMethodHandler>()];
        bus.AddMethodHandlers(handlers);
        try
        {
            await new DBusService(bus, "org.bluez").CreateGattManager1(adapter).RegisterApplicationAsync(path, []);
        }
        catch (DBusErrorReplyException)
        {
            bus.RemoveMethodHandlers(handlers.Select(handler => handler.Path));
            throw;
        }
        return keyboard;
    }

    // Heard says a device asked to hear the keyboard. BlueZ keeps that for a
    // paired device that reconnects, so it is asked once per keyboard served.
    public bool Heard => reports[1].Notifying;

    // Send sends one of Go's reports to the devices that listen.
    public void Send(byte id, byte[] data)
    {
        if (reports.TryGetValue(id, out var characteristic))
        {
            characteristic.Notify(data);
        }
    }

    T Add<T>(T o) where T : IGattObject
    {
        objects.Add(o);
        return o;
    }
}
