using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Xenon;

// The .deb goes in through apt; the AppImage file is replaced.
sealed partial class Update
{
    static readonly string? appImage = Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } path ? path : null;

    // The list entry this install takes, or null for a build run from source.
    static readonly string? platform = Platform();

    // pkexec's exit code when the person closed its password prompt.
    const int dismissed = 126;

    // The .deb's installer, which its polkit action names, so the password
    // prompt says xenon wants to install an update.
    const string installer = "/usr/lib/xenon/install-update";

    Found? found;

    static bool Installed => platform != null;

    static string? Platform()
    {
        var arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x86_64";
        if (appImage != null)
        {
            return $"linux-{arch}-appimage";
        }
        if (AppContext.BaseDirectory == "/usr/lib/xenon/" && File.Exists("/var/lib/dpkg/info/xenon.list"))
        {
            return $"linux-{arch}";
        }
        return null;
    }

    async Task<string?> Find(bool now)
    {
        var answer = await Ask(platform!, now);
        found = answer.File != null ? answer : found;
        return answer.Version;
    }

    static bool Metered()
    {
        Gio.Module.Initialize();
        return Gio.NetworkMonitorHelper.GetDefault().GetNetworkMetered();
    }

    // $1 is Go's file and $2 its SHA-256. The copy is checked again where
    // only the installer can write, so nobody swaps it after Go's check.
    // $3 is the AppImage, renamed over so it is never half written.
    const string replaceAppImage = """
        set -e
        dir=$(mktemp -d)
        trap 'rm -rf "$dir"' EXIT
        file="$dir/$(basename "$1")"
        cp -- "$1" "$file"
        echo "$2  $file" | sha256sum -c --quiet
        install -m 755 "$file" "$3.new"
        mv -f "$3.new" "$3"
        """;

    async Task<bool> Put()
    {
        var installed = appImage != null ? await ReplaceAppImage(appImage) : await AsRoot(installer, found!.File!, found.Sha256!);
        if (installed)
        {
            Relaunch(appImage ?? Environment.ProcessPath!);
            Quit();
        }
        return installed;
    }

    // A folder xenon may not write to asks for a password.
    async Task<bool> ReplaceAppImage(string target)
    {
        string[] replace = ["sh", "-c", replaceAppImage, "sh", found!.File!, found.Sha256!, target];
        return await Run(replace) == 0 || await AsRoot(replace);
    }

    // AsRoot answers false when the person closed pkexec's password prompt.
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
        Process.Start("sh", ["-c", "while kill -0 \"$1\" 2>/dev/null; do sleep 0.2; done; exec \"$0\"", program, Environment.ProcessId.ToString(CultureInfo.InvariantCulture)]);
}
