using Tmds.DBus.Protocol;
using Xenon.DBus;
using Xenon.DBus.Served;

namespace Xenon;

// Advertisement tells devices nearby that this computer serves a service
// they can connect to: listed in their Bluetooth settings while
// discoverable, or only found by a device it paired with already. A keyboard
// says its name and that it is a keyboard; a doorbell only its service.
sealed class Advertisement : DBusHandler, ILEAdvertisement1Handler, ILEAdvertisement1Properties
{
    const ushort keyboardAppearance = 0x03c1;

    readonly LEAdvertisingManager1 manager;
    readonly string? keyboard;

    Advertisement(DBusConnection bus, string adapter, string path, string service, string? keyboard, bool discoverable) : base(bus, path, handlesChildPaths: false)
    {
        manager = new DBusService(bus, "org.bluez").CreateLEAdvertisingManager1(adapter);
        this.keyboard = keyboard;
        ServiceUUIDs = [service];
        Discoverable = discoverable;
    }

    public string Type => "peripheral";
    public string[] ServiceUUIDs { get; }
    public ushort Appearance => keyboardAppearance;
    public string LocalName => keyboard ?? "";
    public bool Discoverable { get; }

    // Start advertises service, as the object at path, on the adapter at
    // adapter until Stop; keyboard is the keyboard's name, or null for none.
    public static async Task<Advertisement> Start(DBusConnection bus, string adapter, string path, string service, string? keyboard, bool discoverable)
    {
        var advertisement = new Advertisement(bus, adapter, path, service, keyboard, discoverable);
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
            await manager.UnregisterAdvertisementAsync(Path);
        }
        catch (DBusErrorReplyException)
        {
            // BlueZ released it already, as it does when the adapter goes.
        }
        Connection.RemoveMethodHandler(Path);
    }

    public ValueTask ReleaseAsync() => default;

    public ValueTask HandleGetPropertyAsync(ILEAdvertisement1Handler.GetPropertyContext context) => context.Handle(this);

    // BlueZ reads the advertisement from GetAll, which leaves a name and
    // appearance out but for a keyboard: a 128-bit service UUID leaves no room.
    public ValueTask HandleGetAllPropertiesAsync(ILEAdvertisement1Handler.GetAllPropertiesContext context) =>
        keyboard != null ? context.Handle(this) : context.Handle(type: Type, serviceUUIDs: ServiceUUIDs, discoverable: Discoverable);
}
