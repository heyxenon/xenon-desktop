using Tmds.DBus.Protocol;
using Xenon.DBus.Served;

namespace Xenon;

// A GATT application is the services, characteristics and descriptors an app
// serves BlueZ, each an object on the system bus under the application's
// path. BlueZ reads them all from the application's GetManagedObjects.

interface IGattObject
{
    string Path { get; }
    string Interface { get; }
    Dictionary<string, VariantValue> Properties { get; }
}

sealed class GattApplication(DBusConnection bus, string path, IGattObject[] objects)
    : DBusHandler(bus, path, handlesChildPaths: false), IObjectManagerHandler
{
    public ValueTask<Dictionary<ObjectPath, Dictionary<string, Dictionary<string, VariantValue>>>> GetManagedObjectsAsync() =>
        new(objects.ToDictionary(o => new ObjectPath(o.Path), o => new Dictionary<string, Dictionary<string, VariantValue>> { [o.Interface] = o.Properties }));
}

sealed class GattService(DBusConnection bus, string path, string uuid)
    : DBusHandler(bus, path, handlesChildPaths: false), IGattService1Handler, IGattObject
{
    public string Interface => "org.bluez.GattService1";

    public Dictionary<string, VariantValue> Properties => new()
    {
        ["UUID"] = uuid,
        ["Primary"] = true,
    };
}

// Value is what a read answers. Notify changes it, and BlueZ sends it to
// every device that asked to be notified.
sealed class GattCharacteristic(DBusConnection bus, string path, GattService service, string uuid, string[] flags, byte[] value)
    : DBusHandler(bus, path, handlesChildPaths: false), IGattCharacteristic1Handler, IGattCharacteristic1Properties, IGattObject
{
    public byte[] Value { get; private set; } = value;

    public string Interface => "org.bluez.GattCharacteristic1";

    public Dictionary<string, VariantValue> Properties => new()
    {
        ["UUID"] = uuid,
        ["Service"] = new ObjectPath(service.Path),
        ["Flags"] = VariantValue.Array(flags),
        ["Value"] = VariantValue.Array(Value),
    };

    public void Notify(byte[] value)
    {
        Value = value;
        Connection.EmitGattCharacteristic1PropertiesChanged(Path, value: value);
    }

    public ValueTask<byte[]> ReadValueAsync(Dictionary<string, VariantValue> options) => new(Value);

    // Writes are the HID control point and protocol mode, which a keyboard
    // that only has report mode and never sleeps can take and ignore.
    public ValueTask WriteValueAsync(byte[] value, Dictionary<string, VariantValue> options) => default;

    // Notifying says some device asked to hear Value's changes; BlueZ sends
    // each change to every device that did.
    public bool Notifying { get; private set; }

    public ValueTask StartNotifyAsync()
    {
        Notifying = true;
        return default;
    }

    public ValueTask StopNotifyAsync()
    {
        Notifying = false;
        return default;
    }

    public ValueTask HandleGetPropertyAsync(IGattCharacteristic1Handler.GetPropertyContext context) => context.Handle(this);

    public ValueTask HandleGetAllPropertiesAsync(IGattCharacteristic1Handler.GetAllPropertiesContext context) => context.Handle(this);
}

sealed class GattDescriptor(DBusConnection bus, string path, GattCharacteristic characteristic, ushort uuid, string[] flags, byte[] value)
    : DBusHandler(bus, path, handlesChildPaths: false), IGattDescriptor1Handler, IGattObject
{
    public string Interface => "org.bluez.GattDescriptor1";

    public Dictionary<string, VariantValue> Properties => new()
    {
        ["UUID"] = Gatt.Uuid(uuid),
        ["Characteristic"] = new ObjectPath(characteristic.Path),
        ["Flags"] = VariantValue.Array(flags),
    };

    public ValueTask<byte[]> ReadValueAsync(Dictionary<string, VariantValue> options) => new(value);
}

static class Gatt
{
    // Uuid is a Bluetooth SIG short UUID in full, e.g. 0x1812 as 00001812-0000-1000-8000-00805f9b34fb.
    public static string Uuid(ushort uuid) => $"0000{uuid:x4}-0000-1000-8000-00805f9b34fb";

    // xenon's pairing service and its one value, the same on every buddy and on the iPhone.
    public const string Pairing = "467fd1c1-b93d-4d88-bf24-dbae665f1920", Paired = "ca3268b8-20c2-41db-b718-e60cebeb1da3";
}
