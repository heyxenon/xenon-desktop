using Tmds.DBus.Protocol;
using Xenon.DBus;
using Xenon.DBus.Served;

namespace Xenon;

// Advertisement tells devices nearby that this computer is a keyboard they
// can connect to: listed in their Bluetooth settings while discoverable, or
// only found by a device it paired with already.
sealed class Advertisement : DBusHandler, ILEAdvertisement1Handler, ILEAdvertisement1Properties
{
    const string path = "/dev/xenon/advertisement";
    const ushort keyboardAppearance = 0x03c1;

    readonly LEAdvertisingManager1 manager;

    Advertisement(DBusConnection bus, string adapter, string name, bool discoverable) : base(bus, path, handlesChildPaths: false)
    {
        manager = new DBusService(bus, "org.bluez").CreateLEAdvertisingManager1(adapter);
        LocalName = name;
        Discoverable = discoverable;
    }

    public string Type => "peripheral";
    // While pairing it shows xenon's pairing service, which xenon on the iPhone looks for.
    public string[] ServiceUUIDs => [Discoverable ? Gatt.Pairing : Gatt.Uuid(0x1812)];
    public ushort Appearance => keyboardAppearance;
    public string LocalName { get; }
    public bool Discoverable { get; }

    // Start advertises the adapter at adapter by name until Stop.
    public static async Task<Advertisement> Start(DBusConnection bus, string adapter, string name, bool discoverable)
    {
        var advertisement = new Advertisement(bus, adapter, name, discoverable);
        bus.AddMethodHandler(advertisement);
        try
        {
            await advertisement.manager.RegisterAdvertisementAsync(path, []);
        }
        catch (DBusErrorReplyException)
        {
            bus.RemoveMethodHandler(path);
            throw;
        }
        return advertisement;
    }

    public async Task Stop()
    {
        try
        {
            await manager.UnregisterAdvertisementAsync(path);
        }
        catch (DBusErrorReplyException)
        {
            // BlueZ released it already, as it does when the adapter goes.
        }
        Connection.RemoveMethodHandler(path);
    }

    public ValueTask ReleaseAsync() => default;

    public ValueTask HandleGetPropertyAsync(ILEAdvertisement1Handler.GetPropertyContext context) => context.Handle(this);

    public ValueTask HandleGetAllPropertiesAsync(ILEAdvertisement1Handler.GetAllPropertiesContext context) => context.Handle(this);
}
