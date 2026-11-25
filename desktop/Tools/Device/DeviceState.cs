using System.Text.Json;
using System.Text.Json.Serialization;
#if WINDOWS
using System.ComponentModel;
using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.RemoteDesktop;
#else
using Tmds.DBus.Protocol;
using Xenon.DBus;
#endif

namespace Xenon;

// No screen_on: Windows only reports display changes to a registered
// listener, and Linux desktops share no call for it. in_front is null while
// the screen is locked. On Linux it comes from AT-SPI, so it is also null
// when the app in front doesn't show itself there, as some apps do only while
// the desktop's accessibility is on. Battery and charging are null without a
// battery.
static class DeviceState
{
    record State(
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InFront,
        bool Locked,
        int? Battery,
        bool? Charging);

#if WINDOWS
    public static Task<object> Run(JsonElement args)
    {
        var locked = Locked();
        var (battery, charging) = Battery();
        string? inFront = null;
        if (!locked)
        {
            inFront = InFront();
        }
        return Task.FromResult<object>(new State(inFront, locked, battery, charging));
    }

    // Locked reads the lock flag of this Windows session.
    static unsafe bool Locked()
    {
        if (!PInvoke.WTSQuerySessionInformation(HANDLE.WTS_CURRENT_SERVER_HANDLE, PInvoke.WTS_CURRENT_SESSION, WTS_INFO_CLASS.WTSSessionInfoEx, out var session, out _))
        {
            throw new Win32Exception();
        }
        var locked = ((WTSINFOEXW*)session.Value)->Data.WTSInfoExLevel1.SessionFlags == PInvoke.WTS_SESSIONSTATE_LOCK;
        PInvoke.WTSFreeMemory(session.Value);
        return locked;
    }

    // Battery returns the charge in percent and whether it's charging, or
    // nulls when Windows reports no battery.
    static (int? Percent, bool? Charging) Battery()
    {
        if (!PInvoke.GetSystemPowerStatus(out var power))
        {
            throw new Win32Exception();
        }
        const byte unknown = 255;
        const byte chargingFlag = 8;
        if (power.BatteryLifePercent == unknown)
        {
            return (null, null);
        }
        return (power.BatteryLifePercent, (power.BatteryFlag & chargingFlag) != 0);
    }

    // InFront names the window in front and its app, as “title” — app.
    static string? InFront()
    {
        var window = PInvoke.GetForegroundWindow();
        if (window.IsNull)
        {
            return null;
        }
        var title = new char[PInvoke.GetWindowTextLength(window) + 1];
        var length = PInvoke.GetWindowText(window, title);
        PInvoke.GetWindowThreadProcessId(window, out var pid);
        using var app = Process.GetProcessById((int)pid);
        return $"“{title.AsSpan(0, length)}” — {app.ProcessName}";
    }

    // HasBattery says whether the computer runs on a battery of its own.
    public static bool HasBattery() => Battery().Percent != null;
#else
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
#endif
}
