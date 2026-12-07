using System.IO.Pipes;
using System.Text.Json;

namespace Xenon;

// Instance keeps one xenon per person. Launching it again hands the running
// one its command line, as a line of JSON, and gets back a line: empty when
// it was done, or why it failed.
static class Instance
{
    static readonly string pipe = $"xenon-{Environment.UserName}";

    // Knock hands a running xenon these arguments and answers what it said,
    // or null when none runs.
    public static string? Knock(string[] args)
    {
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
        try
        {
            client.Connect(100);
        }
        catch (TimeoutException)
        {
            return null;
        }
        // The writer is closed first, as its close flushes, which a pipe the
        // reader has closed refuses.
        using var reader = new StreamReader(client);
        using var writer = new StreamWriter(client) { AutoFlush = true };
        writer.WriteLine(JsonSerializer.Serialize(args));
        return reader.ReadLine() ?? "";
    }

    // Listen answers each knock in turn as it comes, so a signal waiting for Go
    // doesn't keep the next start from getting through.
    public static async Task Listen(Func<string[], Task<string?>> knocked)
    {
        while (true)
        {
            var server = new NamedPipeServerStream(pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            await server.WaitForConnectionAsync();
            _ = Answer(server, knocked);
        }
    }

    static async Task Answer(NamedPipeServerStream server, Func<string[], Task<string?>> knocked)
    {
        await using var _ = server;
        using var reader = new StreamReader(server);
        await using var writer = new StreamWriter(server) { AutoFlush = true };
        string[] args;
        try
        {
            args = JsonSerializer.Deserialize<string[]>(await reader.ReadLineAsync() ?? "[]") ?? [];
        }
        catch (JsonException)
        {
            args = []; // a knock that says nothing just opens the window
        }
        var failed = await knocked(args);
        try
        {
            await writer.WriteLineAsync(failed?.ReplaceLineEndings(" ") ?? "");
        }
        catch (IOException)
        {
            // The start that knocked has gone.
        }
    }
}
