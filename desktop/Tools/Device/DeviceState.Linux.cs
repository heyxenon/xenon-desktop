using System.Text.Json;
using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

static partial class DeviceState
{
    // Run reads logind's lock hint for this session, the active window from
    // AT-SPI, and UPower's display device, which sums up every battery.
    public static async Task<object> Run(JsonElement args)
    {
        var bus = DBusConnection.System;
        var session = new DBusService(bus, "org.freedesktop.login1").CreateSession("/org/freedesktop/login1/session/auto");
        var battery = new DBusService(bus, "org.freedesktop.UPower").CreateDevice("/org/freedesktop/UPower/devices/DisplayDevice");
        var locked = await session.GetLockedHintAsync();
        string? inFront = null;
        if (!locked)
        {
            inFront = await Desktop.InFront();
        }
        if (!await UPowerHasBattery(battery))
        {
            return new State(inFront, locked, null, null);
        }
        var percent = (int)await battery.GetPercentageAsync();
        const uint charging = 1; // UPower's Charging state
        var state = await battery.GetStateAsync();
        return new State(inFront, locked, percent, state == charging);
    }

    // UPowerHasBattery says whether UPower sees a battery. A computer
    // without UPower, as many desktops and servers are, has none it could
    // report.
    static async Task<bool> UPowerHasBattery(Device battery)
    {
        try
        {
            return await battery.GetIsPresentAsync();
        }
        catch (DBusErrorReplyException e) when (e.ErrorName == "org.freedesktop.DBus.Error.ServiceUnknown")
        {
            return false;
        }
    }

    // HasBattery says whether the computer runs on a battery of its own.
    // Linux lists batteries among its power supplies; a battery whose scope is
    // Device powers something else, such as a wireless mouse.
    public static bool HasBattery()
    {
        const string supplies = "/sys/class/power_supply";
        if (!Directory.Exists(supplies))
        {
            return false;
        }
        foreach (var supply in Directory.EnumerateDirectories(supplies))
        {
            var isBattery = ReadSupplyFile(supply, "type") == "Battery";
            var forDevice = ReadSupplyFile(supply, "scope") == "Device";
            if (isBattery && !forDevice)
            {
                return true;
            }
        }
        return false;
    }

    // ReadSupplyFile reads one of a power supply's files, or "" when it has none.
    static string ReadSupplyFile(string supply, string name)
    {
        var file = Path.Combine(supply, name);
        if (!File.Exists(file))
        {
            return "";
        }
        return File.ReadAllText(file).Trim();
    }
}
