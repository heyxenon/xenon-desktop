using System.IO.Pipes;

namespace Xenon;

// Instance keeps one xenon per person. Launching it again opens the running one.
static class Instance
{
    static readonly string pipe = $"xenon-{Environment.UserName}";

    // Knock asks a running xenon to open its window, and says whether one did.
    public static bool Knock()
    {
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
        try
        {
            client.Connect(100);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    public static async Task Listen(Action knocked)
    {
        while (true)
        {
            await using var server = new NamedPipeServerStream(pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            await server.WaitForConnectionAsync();
            knocked();
        }
    }
}
