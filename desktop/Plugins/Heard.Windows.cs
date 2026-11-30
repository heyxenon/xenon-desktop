using Microsoft.Win32;
using Windows.Win32;

namespace Xenon;

// Heard tells Go what this computer hears for plugins: the power and the
// screen locking. Windows lets only packaged apps read other apps' notices.
static class Heard
{
    public static readonly string[] Kinds = ["power", "screen"];

    // Power is the event Go works out plugged, unplugged and low from.
    record Power(bool Plugged, int Percent)
    {
        public string Kind => "power";
    }

    // The power as it is comes first, which Go takes as where changes start.
    public static void Start(Action<object> tell)
    {
        if (DeviceState.HasBattery())
        {
            var told = Charge();
            tell(told);
            SystemEvents.PowerModeChanged += (_, changed) =>
            {
                var now = Charge();
                if (changed.Mode == PowerModes.StatusChange && now != told)
                {
                    told = now;
                    tell(now);
                }
            };
        }
        SystemEvents.SessionSwitch += (_, changed) =>
        {
            var state = changed.Reason switch
            {
                SessionSwitchReason.SessionLock => "locked",
                SessionSwitchReason.SessionUnlock => "unlocked",
                _ => null,
            };
            if (state != null)
            {
                tell(new { kind = "screen", state });
            }
        };
    }

    // An AC line status of 1 means it is plugged in.
    static Power Charge()
    {
        PInvoke.GetSystemPowerStatus(out var power);
        return new(power.ACLineStatus == 1, power.BatteryLifePercent);
    }
}
