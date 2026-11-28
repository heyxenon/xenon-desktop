namespace Xenon;

// Source is one way this computer can answer, as Go's "sources" lists it:
// Kind is "local", "account" or "cloud", and State "ready", "loading" or
// "failed", with Why when it failed.
record Source(string Id, string Kind, string Provider, string Name, string? Email, string Model, string State, string? Why, bool InUse)
{
    public bool Checked => InUse && State == "ready";
    public bool Loading => InUse && State == "loading";
    public bool Failed => State == "failed";
}
