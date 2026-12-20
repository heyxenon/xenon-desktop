using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace Xenon;

// Update looks for a newer build once Go runs, then daily, and when the person
// presses Check for updates. Go downloads and checks it; each OS installs it
// in Update.Linux.cs or Update.Windows.cs.
sealed partial class Update
{
    readonly Node node;

    // Go's answer; File is null when there is no newer build.
    sealed record Found(string? Version, string? File, string? Sha256);

    // The version people know, such as 0.2.1; Build tells its builds apart.
    public static readonly string Running = typeof(Update).Assembly.GetName().Version!.ToString(3);

    // The release commit's time in minutes, which the update list compares.
    public static readonly long Build = long.Parse(
        typeof(Update).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(meta => meta.Key == "Build").Value!, CultureInfo.InvariantCulture);

#if DEBUG
    public static bool Can => false;
#else
    public static bool Can => Installed;
#endif

    // The line under Check for updates; only the person's own check sets it.
    public string? Status { get; private set; }
    public bool Failed { get; private set; }
    public bool Busy { get; private set; }

    // The version waiting for a restart.
    public string? Ready { get; private set; }

    public event Action? Changed;

    public Update(Node node)
    {
        this.node = node;
        if (Can)
        {
            node.Started += FirstStart;
        }
    }

    // The node starts again whenever the model changes.
    void FirstStart()
    {
        node.Started -= FirstStart;
        _ = Daily();
    }

    async Task Daily()
    {
        using var day = new PeriodicTimer(TimeSpan.FromDays(1));
        do
        {
            await Look(now: false);
        }
        while (await day.WaitForNextTickAsync());
    }

    public async Task Check()
    {
        Show(Words.General.Checking, busy: true);
        await Look(now: true);
    }

    async Task Look(bool now)
    {
        string? failed = null;
        try
        {
            Ready = await Find(now) ?? Ready;
        }
        catch (InvalidOperationException why)
        {
            failed = why.Message;
        }
        if (now)
        {
            Show(failed ?? (Ready == null ? Words.General.UpToDate : null), failed: failed != null);
        }
        else
        {
            Changed?.Invoke();
        }
    }

    // Put answers false when the person closed the password prompt.
    public async Task Install()
    {
        Show(Words.General.Installing, busy: true);
        try
        {
            if (!await Put())
            {
                Show(null);
            }
        }
        catch (InvalidOperationException)
        {
            Show(Words.General.InstallFailed, failed: true);
        }
    }

    void Show(string? status, bool failed = false, bool busy = false)
    {
        Status = status;
        Failed = failed;
        Busy = busy;
        Changed?.Invoke();
    }

    // Before Go runs there is nothing to ask, so a check can't reach the list.
    async Task<Found> Ask(string platform, bool now)
    {
        if (node.Xenon is not { } xenon)
        {
            throw new InvalidOperationException(Words.General.UpdateUnreachable);
        }
        var ask = new { platform, build = Build, metered = Metered(), now };
        return await xenon.CallAsync<Found>("update", ask);
    }

    // Shutting down the usual way lets Go leave the network first.
    static void Quit() => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
}
