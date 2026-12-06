using System.Reflection;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace Xenon;

// Update keeps xenon current: it looks for a newer build once Go runs, then
// once a day, and whenever the person presses Check for updates. Each OS
// finds and installs it its own way, in Update.Linux.cs and Update.Windows.cs.
sealed partial class Update
{
    readonly Node node;

    // Running is this build's version, as people see it.
    public static readonly string Running = typeof(Update).Assembly.GetName().Version!.ToString(3);

    // Build is this build's number, which the update list compares.
    static readonly long Build = long.TryParse(
        typeof(Update).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(meta => meta.Key == "Build")?.Value, out var build) ? build : 1;

    // Status is the line under Check for updates: checking, up to date, or
    // what went wrong, which Failed marks.
    public string? Status { get; private set; }
    public bool Failed { get; private set; }

    // Ready is the version downloaded and waiting for a restart.
    public string? Ready { get; private set; }

    // Debug builds stay as built.
#if DEBUG
    public static bool Can => false;
#else
    public static bool Can => Installed;
#endif

    // Busy is true while a check the person started or an install runs.
    public bool Busy { get; private set; }

    // Changed comes on the UI thread with each change above.
    public event Action? Changed;

    public Update(Node node)
    {
        this.node = node;
        if (Can)
        {
            node.Started += FirstStart;
        }
    }

    // The node starts again whenever the model changes; the daily look starts once.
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

    // Check is the person's own look, which says how it went.
    public async Task Check()
    {
        Show(Words.General.Checking, busy: true);
        await Look(now: true);
    }

    // A look the person didn't ask for only shows a build that is ready, and
    // leaves the status line to whatever the person started.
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

    // Install puts the waiting build in place and restarts into it. Put
    // answers false when the person closed the password prompt, which leaves
    // things as they were.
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

    // Quit closes xenon the usual way, so Go leaves the network first.
    static void Quit() => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();

    // Charging counts a computer without a battery as plugged in.
    bool Charging => node.Power?.Plugged ?? true;
}
