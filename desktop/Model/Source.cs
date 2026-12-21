namespace Xenon;

// Source is one way this computer can answer, as Go's "sources" lists it:
// Kind is "account", "cloud", "endpoint" or "local", and State "ready" or "failed", with
// Why when it failed; a local model is also "starting", with how much of it
// Downloaded, or "stopped". NotDownloaded is a model offered here, in use
// but not downloaded yet. A "device" one is a model another of the person's
// devices lends, on the device named Device, and can also be "busy", "offline" or "notlent".
sealed record Source(string Id, string Kind, string Provider, string Name, string? Email, string Model, string State, string? Why, bool InUse, int? Downloaded = null, bool NotDownloaded = false, string Device = "")
{
    public bool Failed => State == "failed";

    // Run names what Start or Stop does for the model on this computer: Start
    // while it is stopped or failed, Cancel while it downloads, Stop while it
    // starts, and Stop while it runs too where whileRunning; null for nothing.
    public (string Name, bool Start)? Run(bool whileRunning) => State switch
    {
        "stopped" or "failed" => (Words.Common.Start, true),
        "starting" when Downloaded != null => (Words.Common.Cancel, false),
        "starting" => (Words.Common.Stop, false),
        _ when whileRunning => (Words.Common.Stop, false),
        _ => null,
    };
}
