using System.Text.Json;
using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// LockScreen locks this computer's screen now: logind asks the desktop's
// screen locker to lock this session, as loginctl lock-session does.
static class LockScreen
{
    public static async Task<object> Run(JsonElement args)
    {
        var login = new DBusService(DBusConnection.System, "org.freedesktop.login1");
        await login.CreateSession("/org/freedesktop/login1/session/auto").LockAsync();
        return new { };
    }
}
