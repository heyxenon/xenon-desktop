using System.Text.Json;
#if WINDOWS
using System.ComponentModel;
using Windows.Win32;
#else
using Tmds.DBus.Protocol;
using Xenon.DBus;
#endif

namespace Xenon;

// LockScreen locks this computer's screen now.
static class LockScreen
{
#if WINDOWS
    public static Task<object> Run(JsonElement args)
    {
        if (!PInvoke.LockWorkStation())
        {
            throw new Win32Exception();
        }
        return Task.FromResult<object>(new { });
    }
#else
    // logind asks the desktop's screen locker to lock this session, as loginctl lock-session does.
    public static async Task<object> Run(JsonElement args)
    {
        var login = new DBusService(DBusConnection.System, "org.freedesktop.login1");
        await login.CreateSession("/org/freedesktop/login1/session/auto").LockAsync();
        return new { };
    }
#endif
}
