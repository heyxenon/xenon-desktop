namespace Xenon;

// Provider and its Models mirror Go's "models".
record Provider(string Id, string Name, Provider.Model[] Models)
{
    public record Model(string Id, string Name);
}
