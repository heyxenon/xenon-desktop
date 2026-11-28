using System.Text.Json;

namespace Xenon;

// The half of Bind both platforms share.
sealed partial class Bind
{
    // Web is how the app's JSON names its fields, to Go and on disk.
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    // CallAsync runs a call off the calling thread with args as JSON, and
    // answers null, or why Go refused.
    public async Task<string?> CallAsync(string name, object args)
    {
        try
        {
            await Task.Run(() => Call(name, JsonSerializer.Serialize(args, Web)));
            return null;
        }
        catch (InvalidOperationException failure)
        {
            return failure.Message;
        }
    }
}
