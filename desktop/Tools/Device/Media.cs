using System.Text.Json;
#if WINDOWS
using SharpHook.Data;
using SharpHook.Simulation;
#else
using Tmds.DBus.Protocol;
using Xenon.DBus;
#endif

namespace Xenon;

// Media plays, pauses or skips what is playing, in whichever app plays it.
static class Media
{
#if WINDOWS
    // Windows has one media key for play and pause, which the playing app
    // takes as a toggle, so both press it.
    static readonly Dictionary<string, KeyCode> keys = new()
    {
        ["play"] = KeyCode.VcMediaPlay,
        ["pause"] = KeyCode.VcMediaPlay,
        ["next"] = KeyCode.VcMediaNext,
        ["previous"] = KeyCode.VcMediaPrevious,
    };

    static readonly EventSimulator simulator = EventSimulator.Create("xenon");

    public static Task<object> Run(JsonElement args)
    {
        var key = keys[args.GetProperty("do").GetString()!];
        if (simulator.SimulateKeyPress(key) != UioHookResult.Success || simulator.SimulateKeyRelease(key) != UioHookResult.Success)
        {
            throw new InvalidOperationException("The media key didn't reach Windows.");
        }
        return Task.FromResult<object>(new { });
    }
#else
    // Each MPRIS player owns a bus name under this one.
    const string mpris = "org.mpris.MediaPlayer2.";

    // The player that is playing hears it, or else the first one, as a media key would.
    public static async Task<object> Run(JsonElement args)
    {
        var player = await Playing();
        await (args.GetProperty("do").GetString() switch
        {
            "play" => player.PlayAsync(),
            "pause" => player.PauseAsync(),
            "next" => player.NextAsync(),
            _ => player.PreviousAsync(),
        });
        return new { };
    }

    static async Task<Player> Playing()
    {
        var bus = DBusConnection.Session;
        var all = (await bus.ListServicesAsync())
            .Where(name => name.StartsWith(mpris))
            .Select(name => new DBusService(bus, name).CreatePlayer("/org/mpris/MediaPlayer2"))
            .ToList();
        foreach (var player in all)
        {
            try
            {
                if (await player.GetPlaybackStatusAsync() == "Playing")
                {
                    return player;
                }
            }
            catch (DBusExceptionBase)
            {
                // A player that doesn't answer isn't the one playing.
            }
        }
        return all.FirstOrDefault() ?? throw new InvalidOperationException("No app on this computer plays media now.");
    }
#endif
}
