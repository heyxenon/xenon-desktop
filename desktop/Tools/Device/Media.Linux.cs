using System.Text.Json;
using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// MPRIS tells the player that is playing, or else the first one, as a media key would.
static partial class Media
{
    // Each MPRIS player owns a bus name under this one.
    const string mpris = "org.mpris.MediaPlayer2.";

    public static async Task<object> Run(JsonElement args)
    {
        var doing = args.GetProperty("do").GetString();
        var player = await PlayerInFront();
        await (doing switch
        {
            "play" => player.PlayAsync(),
            "pause" => player.PauseAsync(),
            "next" => player.NextAsync(),
            "previous" => player.PreviousAsync(),
            _ => throw new ArgumentException(Words.Tools.MediaUnknown(doing ?? "")),
        });
        return new { };
    }

    static async Task<Player> PlayerInFront()
    {
        var bus = DBusConnection.Session;
        var all = (await bus.ListServicesAsync())
            .Where(name => name.StartsWith(mpris, StringComparison.Ordinal))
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
        return all.FirstOrDefault() ?? throw new InvalidOperationException(Words.Tools.MediaSilent);
    }
}
