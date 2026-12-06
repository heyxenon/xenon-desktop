using System.ComponentModel;
using System.Text.Json;
using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.RemoteDesktop;

namespace Xenon;

static partial class DeviceState
{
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
}
