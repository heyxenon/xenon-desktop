using System.IO.Pipes;
using System.Text.Json;

namespace Xenon;

// Instance keeps one xenon per person. Launching it again hands the running
// one its command line, which opens its window unless it asks for more.
static class Instance
{
    static readonly string pipe = $"xenon-{Environment.UserName}";

    // Knock hands a running xenon these arguments, and says whether one took them.
    public static bool Knock(string[] args)
    {
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
        try
        {
            client.Connect(100);
        }
        catch (TimeoutException)
        {
            return false;
        }
        JsonSerializer.Serialize(client, args);
        return true;
    }

    public static async Task Listen(Action<string[]> knocked)
    {
        while (true)
        {
            await using var server = new NamedPipeServerStream(pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            await server.WaitForConnectionAsync();
            string[] args;
            try
            {
                args = await JsonSerializer.DeserializeAsync<string[]>(server) ?? [];
            }
            catch (JsonException)
            {
                args = []; // a knock that says nothing just opens the window
            }
            knocked(args);
        }
    }
}
