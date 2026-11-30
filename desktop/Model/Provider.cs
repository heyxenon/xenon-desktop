namespace Xenon;

// Provider and its Models mirror Go's "models"; a model offered to run here
// also has the bytes it downloads and what it's good for.
record Provider(string Id, string Name, Provider.Model[] Models)
{
    public record Model(string Id, string Name, long Size = 0, string About = "");
}
