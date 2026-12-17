using System.Text.Json;
using System.Text.Json.Serialization;

namespace Xenon;

// Provider and its Models mirror Go's "models": ApiKey names a cloud
// provider's key, which an account's provider has none of, and a model
// offered to run here also has the bytes it downloads and the word for what
// it's good for.
sealed record Provider(string Id, string Name, Provider.Model[] Models, [property: JsonPropertyName("api_key")] string? ApiKey = null)
{
    public sealed record Model(string Id, string Name, long Size = 0, JsonElement? About = null);
}
