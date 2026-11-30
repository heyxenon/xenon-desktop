namespace Xenon;

// Source is one way this computer can answer, as Go's "sources" lists it:
// Kind is "account", "cloud" or "local", and State "ready" or "failed", with
// Why when it failed; a local model is also "starting", with how much of it
// Downloaded, or "stopped". NotDownloaded is a model offered here, in use
// but not downloaded yet.
record Source(string Id, string Kind, string Provider, string Name, string? Email, string Model, string State, string? Why, bool InUse, int? Downloaded = null, bool NotDownloaded = false)
{
    public bool Failed => State == "failed";
}
