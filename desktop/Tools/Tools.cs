using System.Text.Json;

namespace Xenon;

// The tools this app runs. Go describes each to the model, in
// shared/libxenon/tools/<name>.jsonc.
static class Tools
{
    static readonly Dictionary<string, Func<JsonElement, Task<object>>> all = new()
    {
        ["device_state"] = DeviceState.Run,
    };

    static readonly JsonSerializerOptions json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static IEnumerable<string> Names => all.Keys;

    // Answer runs the call from a "tool" event and returns what Call("result") takes.
    public static async Task<string> Answer(JsonElement call)
    {
        var id = call.GetProperty("id").GetString();
        try
        {
            var name = call.GetProperty("name").GetString()!;
            var run = all[name];
            var result = await run(call.GetProperty("arguments"));
            return JsonSerializer.Serialize(new { id, result }, json);
        }
        catch (Exception e)
        {
            return JsonSerializer.Serialize(new { id, error = e.Message }, json);
        }
    }
}
