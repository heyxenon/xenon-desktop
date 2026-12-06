using Velopack;
using Velopack.Sources;
using Windows.Networking.Connectivity;

namespace Xenon;

// Velopack finds, downloads and installs the build from its own feed. Its
// feed isn't signed, so a build is taken only when its full package matches
// the windows-x64 entry of xenon's signed list; Velopack then checks the
// download against that same hash.
sealed partial class Update
{
    record Signed(string? Sha256, long Size);

    static readonly UpdateManager manager = new(new SimpleWebSource("https://heyxenon.com/files/windows"));

    UpdateInfo? found;

    // A build run from source isn't installed through Velopack, so it can't update.
    static bool Installed => manager.IsInstalled;

    async Task<string?> Find(bool now)
    {
        if (node.Xenon is not { } xenon || (!now && Metered() && !Charging))
        {
            return null;
        }
        UpdateInfo? newer = null;
        await Unreachable(async () => newer = await manager.CheckForUpdatesAsync());
        if (newer == null)
        {
            return null;
        }
        var signed = await Task.Run(() => xenon.Call<Signed>("update.release", new { platform = "windows-x64" }));
        if (!Matches(newer.TargetFullRelease, signed))
        {
            throw new InvalidOperationException(Words.General.UpdateUnsigned);
        }
        await Unreachable(() => manager.DownloadUpdatesAsync(newer));
        found = newer;
        return newer.TargetFullRelease.Version.ToString();
    }

    // A list without the entry has an empty hash, which matches nothing.
    static bool Matches(VelopackAsset package, Signed signed) =>
        package.Size == signed.Size && !string.IsNullOrEmpty(signed.Sha256) && string.Equals(package.SHA256, signed.Sha256, StringComparison.OrdinalIgnoreCase);

    // Unreachable turns Velopack's network failures into the words Go uses for its own.
    static async Task Unreachable(Func<Task> fetch)
    {
        try
        {
            await fetch();
        }
        catch (Exception failure) when (failure is HttpRequestException or IOException or TaskCanceledException)
        {
            throw new InvalidOperationException(Words.General.UpdateUnreachable, failure);
        }
    }

    // Fixed and Variable are the costs of a metered connection.
    static bool Metered() =>
        NetworkInformation.GetInternetConnectionProfile()?.GetConnectionCost().NetworkCostType is NetworkCostType.Fixed or NetworkCostType.Variable;

    // Velopack's updater waits for xenon to quit, installs, and starts it again.
    Task<bool> Put()
    {
        manager.WaitExitThenApplyUpdates(found!.TargetFullRelease, silent: true, restart: true);
        Quit();
        return Task.FromResult(true);
    }
}
