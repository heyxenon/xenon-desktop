using Velopack;
using Velopack.Sources;
using Windows.Networking.Connectivity;

namespace Xenon;

// Velopack finds, downloads and installs the build from its own feed.
sealed partial class Update
{
    static readonly UpdateManager manager = new(new SimpleWebSource("https://heyxenon.com/files/windows"));

    UpdateInfo? found;

    // A build run from source isn't installed through Velopack, so it can't update.
    public static bool Can => manager.IsInstalled;

    async Task<string?> Find(bool now)
    {
        if (!now && Metered() && !Charging)
        {
            return null;
        }
        try
        {
            if (await manager.CheckForUpdatesAsync() is not { } newer)
            {
                return null;
            }
            await manager.DownloadUpdatesAsync(newer);
            found = newer;
            return newer.TargetFullRelease.Version.ToString();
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
