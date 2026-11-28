using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Xenon;

// PowerShell on Windows and a bash login shell on Linux, in xenon's
// files folder, stopped after two minutes or when Go cancels the call.
static class RunCommand
{
    static readonly TimeSpan limit = TimeSpan.FromMinutes(2);
    // A command that starts a program and leaves it running, such as
    // `firefox &` or `xdg-open`, leaves it holding the output pipes, so they
    // may never close. After the shell ends, xenon waits this long for the
    // rest of the output, then returns what it has.
    static readonly TimeSpan grace = TimeSpan.FromSeconds(1);
    const int keptCharacters = 8_000;

    public static async Task<object> Run(JsonElement args, CancellationToken stop)
    {
        var command = args.GetProperty("command").GetString()!;
        using var shell = Process.Start(Shell(command))!;
        // A command that waits for input gets none, so it ends.
        shell.StandardInput.Close();
        // Read both streams while it runs, so a full pipe can't stall it, into
        // one output in the order the lines came, as a terminal shows them.
        var printed = new StringBuilder();
        var reading = Task.WhenAll(Collect(shell.StandardOutput, printed), Collect(shell.StandardError, printed));

        var finished = await ExitsInTime(shell, stop);
        if (!finished)
        {
            shell.Kill(entireProcessTree: true);
        }
        stop.ThrowIfCancellationRequested();
        await Task.WhenAny(reading, Task.Delay(grace));

        var output = Tail(Snapshot(printed));
        if (!finished)
        {
            throw new TimeoutException($"Stopped after two minutes. It printed: {output}");
        }
        return new { exitCode = shell.ExitCode, output };
    }

    // ExitsInTime waits for the shell to exit, and says whether it did within
    // the limit and before stop.
    static async Task<bool> ExitsInTime(Process shell, CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(limit);
        try
        {
            await shell.WaitForExitAsync(timeout.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    // Collect copies a stream into the output a whole line at a time, so lines
    // from the two streams never run together, and what came so far can be
    // read at any time.
    static async Task Collect(StreamReader stream, StringBuilder output)
    {
        while (true)
        {
            var line = await stream.ReadLineAsync();
            if (line == null)
            {
                return;
            }
            lock (output)
            {
                output.AppendLine(line);
            }
        }
    }

    // Snapshot is the output collected so far.
    static string Snapshot(StringBuilder collected)
    {
        lock (collected)
        {
            return collected.ToString().Trim();
        }
    }

    static ProcessStartInfo Shell(string command)
    {
        var start = new ProcessStartInfo
        {
            WorkingDirectory = FilesFolder(),
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        };
#if WINDOWS
        start.FileName = "powershell.exe";
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-Command");
        start.ArgumentList.Add("[Console]::OutputEncoding = [Text.Encoding]::UTF8; " + command);
#else
        start.FileName = "/bin/bash";
        start.ArgumentList.Add("-lc");
        // Errors go into the same pipe as the rest, so the output keeps the
        // order things were printed in, as a terminal shows it.
        start.ArgumentList.Add("exec 2>&1; " + command);
#endif
        return start;
    }

    // FilesFolder is xenon's files folder, so commands work on the files people send and share.
    static string FilesFolder()
    {
        Directory.CreateDirectory(Node.Files);
        return Node.Files;
    }

    // Tail keeps the end of long output, where errors and results usually are.
    static string Tail(string text)
    {
        if (text.Length <= keptCharacters)
        {
            return text;
        }
        return "…" + text[^keptCharacters..];
    }
}
