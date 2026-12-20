namespace Xenon;

// Plugin is one of the programs xenon wrote to run on this computer, as Go's
// "plugins" lists it: it thinks about Prompt, or runs code that may use only
// Tools. Ran is when it last ran, Problem why that run failed, and Next when
// its next schedule comes while it is on.
sealed record Plugin(string Name, string Title, string About, When[] When, string[]? Tools, string? Prompt, bool On, DateTimeOffset? Ran, string? Problem, DateTimeOffset? Next);

// When is one of the triggers that set a plugin off: the schedule At, or the event it is On.
sealed record When(string? At, string? On, string? State, string[]? Words, string? Name, double? Lat, double? Lon, double? Metres);

// Everywhere is every device's plugins, as Go's "plugins.everywhere" lists
// them, this device first, and whether Pause all is on.
sealed record Everywhere(bool Paused, DevicePlugins[] Devices);

// DevicePlugins is one device's plugins; a device that is away is not listed, and
// Problem is why a device that is online didn't list them.
sealed record DevicePlugins(string Device, bool Online, Plugin[] Plugins, string? Problem);

// PluginRun is one of a plugin's runs, Go's Ran: its Outcome is ran, late,
// skipped, failed or refused, and Why says why it didn't run as it should.
sealed record PluginRun(DateTimeOffset At, string Trigger, string Outcome, string[]? Tools, string? Why);

// Power is what an app tells Go of the power, each time it changes; Go works
// out plugged, unplugged, low and okay from it.
sealed record Power(bool Plugged, int Percent)
{
    public string Kind => "power";
}
