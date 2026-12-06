using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Xenon;

// Go fetches and checks the build; xenon installs it as it was installed:
// the .deb through apt, or the AppImage by replacing its file.
sealed partial class Update
{
    record Found(string? Version, string? File);

    static readonly string? appImage = Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } path ? path : null;

    // The list entry this install takes, or null for a build run from source.
    static readonly string? platform = Platform();

    // pkexec's exit code when the person closed its password prompt.
    const int dismissed = 126;

    string? file;

    public static bool Can => platform != null;

    static string? Platform()
    {
        var arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "amd64";
        if (appImage != null)
        {
            return $"linux-{arch}-appimage";
        }
        if (AppContext.BaseDirectory == "/usr/lib/xenon/" && File.Exists("/var/lib/dpkg/info/xenon.list"))
        {
            return $"linux-{arch}-deb";
        }
        return null;
    }

    async Task<string?> Find(bool now)
    {
        if (node.Xenon is not { } xenon)
        {
            return null;
        }
        var ask = new { platform, build = Running.Revision, metered = Metered(), charging = Charging, now };
        var found = await Task.Run(() => xenon.Call<Found>("update", ask));
        file = found.File;
        return found.Version;
    }

    static bool Metered()
    {
        Gio.Module.Initialize();
        return Gio.NetworkMonitorHelper.GetDefault().GetNetworkMetered();
    }

    async Task<bool> Put()
    {
        var installed = appImage != null ? await ReplaceAppImage(appImage, file!) : await AsRoot("apt-get", "install", "-y", file!);
        if (installed)
        {
            Relaunch(appImage ?? Environment.ProcessPath!);
            Quit();
        }
        return installed;
    }

    // The new file goes in beside the old and is renamed over it, so the
    // AppImage is never half written. A folder xenon may not write to asks for a password.
    static async Task<bool> ReplaceAppImage(string target, string update)
    {
        var next = Path.Combine(Path.GetDirectoryName(target)!, $".{Path.GetFileName(target)}.new");
        string[] replace = ["sh", "-c", "install -m 755 \"$1\" \"$2\" && mv -f \"$2\" \"$3\"", "sh", update, next, target];
        return await Run(replace) == 0 || await AsRoot(replace);
    }

    // AsRoot runs a command through pkexec's password prompt, and answers
    // false when the person closed the prompt.
    static async Task<bool> AsRoot(params string[] command)
    {
        var exit = await Run(["pkexec", .. command]);
        if (exit != 0 && exit != dismissed)
        {
            throw new InvalidOperationException(Words.General.InstallFailed);
        }
        return exit == 0;
    }

    static async Task<int> Run(string[] command)
    {
        try
        {
            using var run = Process.Start(command[0], command[1..]);
            await run.WaitForExitAsync();
            return run.ExitCode;
        }
        catch (Win32Exception)
        {
            throw new InvalidOperationException(Words.General.InstallFailed);
        }
    }

    // The new xenon starts once this one has gone, as a second xenon would
    // only hand its start to this one.
    static void Relaunch(string program) =>
        Process.Start("sh", ["-c", "while kill -0 \"$1\" 2>/dev/null; do sleep 0.2; done; exec \"$0\"", program, Environment.ProcessId.ToString()]);
}
