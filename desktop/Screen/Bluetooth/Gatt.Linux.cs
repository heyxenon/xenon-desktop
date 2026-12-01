using Tmds.DBus.Protocol;
using Xenon.DBus;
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

sealed class GattApplication : DBusHandler, IObjectManagerHandler
{
    readonly IGattObject[] objects;
    readonly GattManager1 manager;

    GattApplication(DBusConnection bus, string adapter, string path, IGattObject[] objects) : base(bus, path, handlesChildPaths: false)
    {
        this.objects = objects;
        manager = new DBusService(bus, "org.bluez").CreateGattManager1(adapter);
    }

    // Register has BlueZ serve objects as the application at path, on the
    // adapter at adapter, until Unregister.
    public static async Task<GattApplication> Register(DBusConnection bus, string adapter, string path, IGattObject[] objects)
    {
        var application = new GattApplication(bus, adapter, path, objects);
        bus.AddMethodHandlers([application, .. objects.Cast<IPathMethodHandler>()]);
        try
        {
            await application.manager.RegisterApplicationAsync(path, []);
        }
        catch (DBusErrorReplyException)
        {
            application.RemoveHandlers();
            throw;
        }
        return application;
    }

    // Unregister has BlueZ stop serving the application, which drops every
    // device's subscription to it.
    public async Task Unregister()
    {
        try
        {
            await manager.UnregisterApplicationAsync(Path);
        }
        catch (DBusErrorReplyException)
        {
            // BlueZ let it go already, as it does when the adapter goes.
        }
        RemoveHandlers();
    }

    void RemoveHandlers() => Connection.RemoveMethodHandlers([Path, .. objects.Select(o => o.Path)]);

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
// every device that asked to be notified. Written hears each write, with the
// path of the device that wrote it.
sealed class GattCharacteristic(DBusConnection bus, string path, GattService service, string uuid, string[] flags, byte[] value, Action<string, byte[]>? written = null)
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

    public ValueTask WriteValueAsync(byte[] value, Dictionary<string, VariantValue> options)
    {
        if (options.TryGetValue("device", out var device))
        {
            written?.Invoke(device.GetObjectPathAsString(), value);
        }
        return default;
    }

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

sealed class GattDescriptor(DBusConnection bus, string path, GattCharacteristic characteristic, string uuid, string[] flags, byte[] value)
    : DBusHandler(bus, path, handlesChildPaths: false), IGattDescriptor1Handler, IGattObject
{
    public string Interface => "org.bluez.GattDescriptor1";

    public Dictionary<string, VariantValue> Properties => new()
    {
        ["UUID"] = uuid,
        ["Characteristic"] = new ObjectPath(characteristic.Path),
        ["Flags"] = VariantValue.Array(flags),
    };

    public ValueTask<byte[]> ReadValueAsync(Dictionary<string, VariantValue> options) => new(value);
}

static class Gatt
{
    // Uuid is a Bluetooth SIG short UUID in full, e.g. 0x1812 as 00001812-0000-1000-8000-00805f9b34fb.
    public static string Uuid(ushort uuid) => $"0000{uuid:x4}-0000-1000-8000-00805f9b34fb";
}
