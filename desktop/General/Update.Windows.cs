using System.Security.Cryptography;
using System.Text.Json;
using Velopack;
using Velopack.Sources;
using Windows.Networking.Connectivity;

namespace Xenon;

// Go downloads Velopack's full package from the signed list and checks it.
// Velopack then installs only that file: it reads Go's update folder as its
// feed, with a feed file written here from what Go checked.
sealed partial class Update
{
    static readonly string folder = Path.Combine(Node.Network, "update");

    static readonly UpdateManager manager = new(new SimpleFileSource(new DirectoryInfo(folder)));

    UpdateInfo? found;

    // A build run from source isn't installed through Velopack, so it can't update.
    static bool Installed => manager.IsInstalled;

    async Task<string?> Find(bool now)
    {
        var answer = await Ask("windows", now);
        if (answer.File == null)
        {
            return null;
        }
        try
        {
            await WriteFeed(answer);
            found = await manager.CheckForUpdatesAsync();
            if (found != null)
            {
                await manager.DownloadUpdatesAsync(found);
            }
        }
        catch (Exception failure) // Velopack reports its failures as plain exceptions
        {
            throw new InvalidOperationException(Words.General.InstallFailed, failure);
        }
        return found != null ? answer.Version : null;
    }

    // releases.win.json is the feed Velopack reads for its default Windows channel.
    static async Task WriteFeed(Found answer)
    {
        await using var package = File.OpenRead(answer.File!);
        var asset = new
        {
            PackageId = manager.AppId,
            answer.Version,
            Type = "Full",
            FileName = Path.GetFileName(answer.File),
            SHA1 = Convert.ToHexString(await SHA1.HashDataAsync(package)),
            SHA256 = answer.Sha256?.ToUpperInvariant(),
            Size = package.Length,
        };
        await File.WriteAllTextAsync(Path.Combine(folder, "releases.win.json"), JsonSerializer.Serialize(new { Assets = new[] { asset } }));
    }

    // Fixed and Variable are the costs of a metered connection.
    static bool Metered() =>
        NetworkInformation.GetInternetConnectionProfile()?.GetConnectionCost().NetworkCostType is NetworkCostType.Fixed or NetworkCostType.Variable;

    // Velopack's updater waits for xenon to quit, installs, and starts it again.
    Task<bool> Put()
    {
        try
        {
            manager.WaitExitThenApplyUpdates(found!.TargetFullRelease, silent: true, restart: true);
        }
        catch (Exception failure) // as above
        {
            throw new InvalidOperationException(Words.General.InstallFailed, failure);
        }
        Quit();
        return Task.FromResult(true);
    }
}
