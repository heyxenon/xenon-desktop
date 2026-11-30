using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// Heard tells Go what this computer hears for plugins: other apps' notices on
// the session bus, UPower's display device and logind's lock hint. A watch
// that can't start, as without UPower or logind, stays off.
static class Heard
{
    public static readonly string[] Kinds = ["notice", "power", "screen"];

    // Power is the event Go works out plugged, unplugged and low from.
    record Power(bool Plugged, int Percent)
    {
        public string Kind => "power";
    }

    public static void Start(Action<object> tell)
    {
        _ = Task.Run(() => HearNotices(tell));
        _ = Task.Run(() => HearPower(tell));
        _ = Task.Run(() => HearScreen(tell));
    }

    // A monitor of the session bus sees each app's Notify call to the notification server.
    static async Task HearNotices(Action<object> tell)
    {
        if (DBusAddress.Session is not { } bus)
        {
            return;
        }
        var notify = new MatchRule { Type = MessageType.MethodCall, Interface = "org.freedesktop.Notifications", Member = "Notify" };
        try
        {
            await foreach (var heard in DBusConnection.MonitorBusAsync(bus, [notify]))
            {
                using (heard)
                {
                    if (Notice(heard.Message) is { } notice)
                    {
                        tell(notice);
                    }
                }
            }
        }
        catch (DBusExceptionBase)
        {
            // The bus refused a monitor, or closed.
        }
    }

    // Notice is a Notify call as an event, or null for xenon's own or one
    // that doesn't follow the spec.
    static object? Notice(Message call)
    {
        if (call.SignatureAsString != "susssasa{sv}i")
        {
            return null;
        }
        var reader = call.GetBodyReader();
        var app = reader.ReadString();
        var replaces = reader.ReadUInt32();
        reader.ReadString(); // the icon
        var title = reader.ReadString();
        var text = reader.ReadString();
        if (app == Words.App.Name)
        {
            return null;
        }
        // An update names the notice it replaces, so Go skips one whose text didn't change.
        return new { kind = "notice", app, title, text, key = replaces == 0 ? null : replaces.ToString() };
    }

    // The power as it is comes first, which Go takes as where changes start.
    static async Task HearPower(Action<object> tell)
    {
        if (!DeviceState.HasBattery())
        {
            return;
        }
        var battery = new DBusService(DBusConnection.System, "org.freedesktop.UPower").CreateDevice("/org/freedesktop/UPower/devices/DisplayDevice");
        try
        {
            var state = await battery.GetStateAsync();
            var percent = await battery.GetPercentageAsync();
            var told = Charge(state, percent);
            tell(told);
            await battery.WatchPropertiesChangedAsync(changed =>
            {
                state = changed.State ?? state;
                percent = changed.Percentage ?? percent;
                var now = Charge(state, percent);
                if (now != told)
                {
                    told = now;
                    tell(now);
                }
            }, emitOnCapturedContext: false);
        }
        catch (DBusExceptionBase)
        {
            // No UPower.
        }
    }

    // UPower's Charging (1), FullyCharged (4) and PendingCharge (5) all mean it is plugged in.
    static Power Charge(uint state, double percent) => new(state is 1 or 4 or 5, (int)percent);

    // logind tells of changes on the session's own path, not on the auto one it also answers on.
    static async Task HearScreen(Action<object> tell)
    {
        var login = new DBusService(DBusConnection.System, "org.freedesktop.login1");
        try
        {
            var path = await login.CreateManager("/org/freedesktop/login1").GetSessionAsync("auto");
            await login.CreateSession(path).WatchPropertiesChangedAsync(changed =>
            {
                if (changed.LockedHint is { } locked)
                {
                    tell(new { kind = "screen", state = locked ? "locked" : "unlocked" });
                }
            }, emitOnCapturedContext: false);
        }
        catch (DBusExceptionBase)
        {
            // No logind.
        }
    }
}
