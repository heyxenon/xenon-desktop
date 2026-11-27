using System.Collections.Concurrent;
using FlaUI.UIA3;

namespace Xenon;

// UiAutomation runs every UI Automation call on one thread of its own, which
// owns the automation object. Called from xenon's UI thread, UI Automation
// freezes xenon while it waits, and hangs when xenon's own window is in
// front, since that window can't answer the thread that is waiting on it.
static class UiAutomation
{
    static readonly BlockingCollection<Action<UIA3Automation>> jobs = new();

    static UiAutomation()
    {
        var thread = new Thread(Serve) { IsBackground = true, Name = "UI Automation" };
        // MTA, because this thread never pumps window messages, which an STA
        // thread must do for COM calls into it, and UI Automation is COM.
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    // Run runs the job on the automation thread and returns what it returns.
    public static Task<T> Run<T>(Func<UIA3Automation, T> job)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        jobs.Add(automation =>
        {
            try
            {
                done.SetResult(job(automation));
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task;
    }

    // Run runs a job that returns nothing. It reuses Run<T>, so the job
    // returns true only to have something to return.
    public static Task Run(Action<UIA3Automation> job) => Run(automation =>
    {
        job(automation);
        return true;
    });

    // Serve runs the jobs one at a time, for as long as xenon runs.
    static void Serve()
    {
        using var automation = new UIA3Automation();
        foreach (var job in jobs.GetConsumingEnumerable())
        {
            job(automation);
        }
    }
}
