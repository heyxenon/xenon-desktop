namespace Xenon;

// Plugin is one of the programs xenon wrote to run on this computer, as Go's
// "plugins" lists it: it thinks about Prompt, or runs code that may use only
// Tools. Ran is when it last ran, and Problem why that run failed.
record Plugin(string Name, string Title, string About, When[] When, string[]? Tools, string? Prompt, bool On, DateTimeOffset? Ran, string? Problem);

// When is one of the triggers that set a plugin off: the schedule At, or the event it is On.
record When(string? At, string? On, string? State, string[]? Words, string? Name, double? Lat, double? Lon, double? Metres);

// Power is what an app tells Go of the power, each time it changes; Go works
// out plugged, unplugged and low from it.
record Power(bool Plugged, int Percent)
{
    public string Kind => "power";
}
