using System.ComponentModel;
using System.Text.Json;
using Windows.Win32;

namespace Xenon;

// LockScreen locks this computer's screen now.
static class LockScreen
{
    public static Task<object> Run(JsonElement args)
    {
        if (!PInvoke.LockWorkStation())
        {
            throw new Win32Exception();
        }
        return Task.FromResult<object>(new { });
    }
}
