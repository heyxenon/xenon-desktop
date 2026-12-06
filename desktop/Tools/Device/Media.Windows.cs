using System.Text.Json;
using Windows.Media.Control;

namespace Xenon;

// Windows keeps a media session for the app that plays, which takes play and pause apart.
static partial class Media
{
    public static async Task<object> Run(JsonElement args)
    {
        var doing = args.GetProperty("do").GetString();
        var sessions = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var session = sessions.GetCurrentSession() ?? throw new InvalidOperationException(Words.Tools.MediaSilent);
        var done = doing switch
        {
            "play" => await session.TryPlayAsync(),
            "pause" => await session.TryPauseAsync(),
            "next" => await session.TrySkipNextAsync(),
            "previous" => await session.TrySkipPreviousAsync(),
            _ => throw new ArgumentException(Words.Tools.MediaUnknown(doing ?? "")),
        };
        if (!done)
        {
            throw new InvalidOperationException($"The app that plays didn't take {doing}.");
        }
        return new { };
    }
}
