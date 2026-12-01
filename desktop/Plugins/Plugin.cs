namespace Xenon;

// Plugin is one of the programs xenon wrote to run on this computer, as Go's
// "plugins" lists it: Tools are the only tools it may use, and Problem is
// why its last run failed.
record Plugin(string Name, string Title, string About, string[] Tools, bool On, string? Problem);
