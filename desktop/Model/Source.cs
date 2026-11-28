namespace Xenon;

// Source is one way this computer can answer, as Go's "sources" lists it:
// Kind is "account" or "cloud", and State "ready" or "failed", with Why when
// it failed.
record Source(string Id, string Kind, string Provider, string Name, string? Email, string Model, string State, string? Why, bool InUse)
{
    public bool Failed => State == "failed";
}
