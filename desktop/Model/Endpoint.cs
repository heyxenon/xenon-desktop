namespace Xenon;

// A server xenon fills the form in for, such as Ollama.
sealed record EndpointPreset(string Name, string Url, string Protocol);

// EndpointForm is what Go takes for a server of the person's own; an empty Key keeps the saved one.
sealed record EndpointForm(string Name, string Url, string Protocol, string Model, string? Key);

// AddedEndpoint is the model Go answers with once it kept the server.
sealed record AddedEndpoint(string Provider, string Model, string Name);
