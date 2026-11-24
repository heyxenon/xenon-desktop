using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Xenon;

// PowerShell on Windows and a bash login shell on Linux, in xenon's
// workspace folder, stopped after two minutes.
static class RunCommand
{
    static readonly TimeSpan limit = TimeSpan.FromMinutes(2);
    const int keptCharacters = 8_000;

    public static async Task<object> Run(JsonElement args)
    {
        var command = args.GetProperty("command").GetString()!;
        using var shell = Process.Start(Shell(command))!;
        // A command that waits for input gets none, so it ends.
        shell.StandardInput.Close();
        // Read both streams while it runs, so a full pipe can't stall it.
        var printed = shell.StandardOutput.ReadToEndAsync();
        var failed = shell.StandardError.ReadToEndAsync();

        using var timeout = new CancellationTokenSource(limit);
        var timedOut = false;
        try
        {
            await shell.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            shell.Kill(entireProcessTree: true);
            timedOut = true;
        }

        var all = await printed + await failed;
        var output = Tail(all.Trim());
        if (timedOut)
        {
            throw new TimeoutException($"Stopped after {limit.TotalMinutes} minutes. It printed: {output}");
        }
        return new { exitCode = shell.ExitCode, output };
    }

    static ProcessStartInfo Shell(string command)
    {
        var start = new ProcessStartInfo
        {
            WorkingDirectory = Workspace(),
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
        start.ArgumentList.Add(command);
#endif
        return start;
    }

    static string Workspace()
    {
        var folder = Path.Combine(Screen.Home, "workspace");
        Directory.CreateDirectory(folder);
        return folder;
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
